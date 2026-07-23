using Microsoft.AspNetCore.Mvc;
using PharmCRM.Core.DTOs;
using PharmCRM.Core.Interfaces;
using PharmCRM.Core.Entities;
using System;
using System.Threading.Tasks;
using System.Linq;
using System.Collections.Generic;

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
                string sesionCajaIdActiva = "00000000-0000-0000-0000-000000000000";
                decimal totalVentaCalculado = request.Detalles.Sum(d => d.Cantidad * d.PrecioUnitario);

                var resultadoFactura = await _facturacionService.EmitirFacturaAsync(request);

                // 1. Creamos la variable matemática que C# no encontraba
                decimal totalCalculado = request.Detalles.Sum(d => d.Cantidad * d.PrecioUnitario);

                var nuevaVenta = new Venta
                {
                    ClienteId = request.ClienteId,
                    SesionCajaId = request.SesionCajaId,
                    ClienteNombre = request.ClienteNombre,
                    ClienteNitCi = request.ClienteNitCi,
                    TipoPago = request.TipoPago,
                    TotalVenta = totalCalculado, // ✅ ¡Ahora sí la encontrará!
                    // 🔥 EL ARREGLO ESTÁ AQUÍ: Le decimos a C# que la fecha es "AHORA" en formato universal
                    CreatedAt = DateTime.UtcNow
                };

                var respuestaVenta = await _supabaseClient.From<Venta>().Insert(nuevaVenta);
                var ventaInsertada = respuestaVenta.Models.FirstOrDefault();

                if (ventaInsertada == null)
                    return StatusCode(500, new { Error = "No se pudo guardar la cabecera de la venta en la base de datos." });

                var listaDetalles = new List<VentaDetalle>();

                foreach (var detalleDto in request.Detalles)
                {
                    string loteIdStr = detalleDto.LoteId.ToString();

                    listaDetalles.Add(new VentaDetalle
                    {
                        VentaId = ventaInsertada.Id,
                        LoteId = loteIdStr,
                        Cantidad = detalleDto.Cantidad,
                        PrecioUnitario = detalleDto.PrecioUnitario
                    });

                    // Usamos Filter para evitar errores de traducción SQL
                    var loteResponse = await _supabaseClient.From<Lote>()
                        .Filter("id", Postgrest.Constants.Operator.Equals, loteIdStr)
                        .Single();

                    if (loteResponse != null)
                    {
                        loteResponse.StockActual -= detalleDto.Cantidad;
                        await _supabaseClient.From<Lote>().Update(loteResponse);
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
                // 1. Traer lotes que tengan stock mayor a 0
                var responseLotes = await _supabaseClient.From<Lote>()
                    .Filter("stock_actual", Postgrest.Constants.Operator.GreaterThan, 0)
                    .Get();
                var lotes = responseLotes.Models;

                // 2. Traer los productos para saber sus nombres y precios
                var responseProductos = await _supabaseClient.From<Producto>().Get();
                var productos = responseProductos.Models;

                // 3. Unir la información para el frontend
                var catalogo = lotes.Select(l =>
                {
                    var producto = productos.FirstOrDefault(p => p.Id == l.ProductoId);
                    return new
                    {
                        Id = l.ProductoId, // Mantenemos el ID del producto por si se necesita
                        LoteId = l.Id,     // Este es el ID clave que usaremos para vender
                        Nombre = producto?.NombreComercial ?? "Producto Desconocido",
                        Precio = producto?.PrecioVenta ?? 0,
                        Stock = l.StockActual,
                        Controlado = producto?.Controlado ?? false
                    };
                }).ToList();

                return Ok(catalogo);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { Error = "Error al obtener el catálogo", Detalle = ex.Message });
            }
        }
    }
}