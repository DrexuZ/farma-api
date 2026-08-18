using Microsoft.AspNetCore.Mvc;
using PharmCRM.Core.DTOs;
using PharmCRM.Core.Interfaces;
using PharmCRM.Core.Entities;
using System;
using System.Threading.Tasks;
using System.Linq;
using System.Collections.Generic;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;

namespace PharmCRM.API.Controllers
{
    [ApiController]
    [Route("api/v1/[controller]")]
    public class PosController : ControllerBase
    {
        private readonly IFacturacionService _facturacionService;
        private readonly Supabase.Client _supabaseClient;

        // El constructor inyecta los servicios una sola vez para todos los métodos
        public PosController(IFacturacionService facturacionService, Supabase.Client supabaseClient)
        {
            _facturacionService = facturacionService;
            _supabaseClient = supabaseClient;
        }

        // ====================================================================
        // ENDPOINT 1: PROCESAR VENTA (POST)
        // ====================================================================
        [HttpPost("procesar-venta")]
        public async Task<IActionResult> ProcesarVenta([FromBody] VentaRequestDTO request)
        {
            try
            {
                // ── Validaciones de sesión de caja ──────────────────────────
                // El precio, el stock y la sucursal se resuelven desde la BD:
                // el cliente JAMÁS dicta el importe ni puede vender sin turno.
                var usuarioId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (string.IsNullOrWhiteSpace(usuarioId))
                    return Unauthorized(new { Error = "Sesión inválida. Vuelva a iniciar sesión." });

                if (string.IsNullOrWhiteSpace(request.SesionCajaId))
                    return BadRequest(new { Error = "No hay una caja abierta. Abra caja antes de vender." });

                var responseCaja = await _supabaseClient.From<SesionCaja>()
                    .Filter("id", Postgrest.Constants.Operator.Equals, request.SesionCajaId)
                    .Get();
                var caja = responseCaja.Models.FirstOrDefault();

                if (caja == null || caja.Estado != "ABIERTA")
                    return BadRequest(new { Error = "La sesión de caja no existe o no está abierta." });

                if (caja.UsuarioId != usuarioId)
                    return StatusCode(403, new { Error = "Esta caja pertenece a otro cajero." });

                if (request.Detalles == null || request.Detalles.Count == 0)
                    return BadRequest(new { Error = "La venta no tiene productos." });

                // ── Resolver precios y stock desde la BD ────────────────────
                var listaDetalles = new List<VentaDetalle>();
                decimal totalCalculado = 0;

                foreach (var detalleDto in request.Detalles)
                {
                    if (detalleDto.Cantidad <= 0)
                        return BadRequest(new { Error = "La cantidad de un producto no puede ser cero o negativa." });

                    string loteIdStr = detalleDto.LoteId.ToString();

                    // Lote y producto reales (precio de BD, no del cliente)
                    var loteResponse = await _supabaseClient.From<Lote>()
                        .Filter("id", Postgrest.Constants.Operator.Equals, loteIdStr)
                        .Single();
                    if (loteResponse == null)
                        return NotFound(new { Error = $"El lote {loteIdStr} no existe." });

                    if (loteResponse.StockActual < detalleDto.Cantidad)
                        return StatusCode(409, new
                        {
                            Error = "Stock insuficiente",
                            LoteId = loteIdStr,
                            Disponible = loteResponse.StockActual,
                            Solicitado = detalleDto.Cantidad
                        });

                    var responseProducto = await _supabaseClient.From<Producto>()
                        .Filter("id", Postgrest.Constants.Operator.Equals, loteResponse.ProductoId)
                        .Single();
                    var precioReal = responseProducto?.PrecioVenta ?? detalleDto.PrecioUnitario;

                    listaDetalles.Add(new VentaDetalle
                    {
                        VentaId = null, // se asigna tras insertar la cabecera
                        LoteId = loteIdStr,
                        Cantidad = detalleDto.Cantidad,
                        PrecioUnitario = precioReal
                    });
                    totalCalculado += precioReal * detalleDto.Cantidad;
                    // Sincronizamos el request para que la factura use el precio real
                    detalleDto.PrecioUnitario = precioReal;
                }

                var resultadoFactura = await _facturacionService.EmitirFacturaAsync(request);

                var nuevaVenta = new Venta
                {
                    ClienteId = request.ClienteId,
                    SesionCajaId = request.SesionCajaId,
                    ClienteNombre = request.ClienteNombre,
                    ClienteNitCi = request.ClienteNitCi,
                    TipoPago = request.TipoPago,
                    TotalVenta = totalCalculado,
                    SucursalId = caja.SucursalId, // 🔒 la venta queda atada a la sucursal del turno
                    CreatedAt = DateTime.UtcNow
                };

                var respuestaVenta = await _supabaseClient.From<Venta>().Insert(nuevaVenta);
                var ventaInsertada = respuestaVenta.Models.FirstOrDefault();

                if (ventaInsertada == null)
                    return StatusCode(500, new { Error = "No se pudo guardar la cabecera de la venta en la base de datos." });

                foreach (var det in listaDetalles)
                {
                    det.VentaId = ventaInsertada.Id;

                    // Descontamos stock con el precio real ya resuelto
                    var lote = await _supabaseClient.From<Lote>()
                        .Filter("id", Postgrest.Constants.Operator.Equals, det.LoteId)
                        .Single();
                    if (lote != null)
                    {
                        lote.StockActual -= det.Cantidad;
                        await _supabaseClient.From<Lote>().Update(lote);
                    }
                }

                if (listaDetalles.Any())
                {
                    await _supabaseClient.From<VentaDetalle>().Insert(listaDetalles);
                }

                return Ok(new
                {
                    Mensaje = "Venta procesada y guardada exitosamente.",
                    VentaId = ventaInsertada.Id,
                    TotalVenta = totalCalculado,
                    SucursalId = caja.SucursalId,
                    Factura = resultadoFactura
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { Error = "Error interno al procesar la venta", Detalle = ex.Message });
            }
        }

        // ====================================================================
        // ENDPOINT 2: OBTENER CATÁLOGO (GET)
        // ====================================================================
        [HttpGet("catalogo")]
        public async Task<IActionResult> ObtenerCatalogo()
        {
            try
            {
                // 1. Traer TODOS los lotes (incluye stock 0 para mostrar los productos agotados)
                var responseLotes = await _supabaseClient.From<Lote>().Get();
                var lotes = responseLotes.Models;

                // 2. Traer los productos para saber sus nombres y precios
                var responseProductos = await _supabaseClient.From<Producto>().Get();
                var listaProductos = responseProductos.Models;

                // 2.1 Traer las categorías para agrupar los productos como en una app de delivery
                var responseCategorias = await _supabaseClient.From<Categoria>().Get();
                var categorias = responseCategorias.Models;

                // 3. Unir la información para el frontend.
                //    - Si el producto tiene al menos un lote con stock, se muestran esos lotes según su stock.
                //    - Si el producto está totalmente agotado, se emite UN solo registro (stock 0) para
                //      que siga siendo visible y buscable por el cajero.
                var catalogo = lotes
                    .GroupBy(l => l.ProductoId)
                    .SelectMany(grupo =>
                    {
                        var lotesConStock = grupo.Where(l => l.StockActual > 0).ToList();
                        return lotesConStock.Any() ? lotesConStock : grupo.Take(1).ToList();
                    })
                    .Select(l =>
                    {
                        var producto = listaProductos.FirstOrDefault(p => p.Id == l.ProductoId);
                        var categoria = producto?.CategoriaId != null
                            ? categorias.FirstOrDefault(c => c.Id == producto.CategoriaId)
                            : null;
                        return new
                        {
                            Id = l.ProductoId, // Mantenemos el ID del producto por si se necesita
                            LoteId = l.Id,     // Este es el ID clave que usaremos para vender
                            Nombre = producto?.NombreComercial ?? "Producto Desconocido",
                            Precio = producto?.PrecioVenta ?? 0,
                            Stock = l.StockActual,
                            Controlado = producto?.Controlado ?? false,
                            FotoUrl = producto?.FotoUrl,
                            CategoriaId = producto?.CategoriaId,
                            CategoriaNombre = categoria?.Nombre,
                            CategoriaIcono = categoria?.Icono,
                            Sku = producto?.Sku,
                            CodigoBarras = producto?.CodigoBarras,
                            NombreGenerico = producto?.NombreGenerico,
                            Concentracion = producto?.Concentracion,
                            Presentacion = producto?.Presentacion,
                            PrecioVenta = producto?.PrecioVenta ?? 0,
                            PrecioCompra = producto?.PrecioCompra ?? 0,
                            FechaActualizacionPrecio = producto?.FechaActualizacionPrecio,
                            StockMinimo = producto?.StockMinimo ?? 0,
                            Marca = producto?.Marca,
                            Distribuidor = producto?.Distribuidor,
                            PaisOrigen = producto?.PaisOrigen,
                            RegistroSanitario = producto?.RegistroSanitario,
                            Composicion = producto?.Composicion
                        };
                    })
                    .ToList();

                return Ok(catalogo);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { Error = "Error al obtener el catálogo", Detalle = ex.Message });
            }
        }
    }
}