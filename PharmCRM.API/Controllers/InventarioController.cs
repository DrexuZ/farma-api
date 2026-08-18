using Microsoft.AspNetCore.Mvc;
using PharmCRM.Core.Entities;
using System;
using System.Threading.Tasks;
using System.Linq;

namespace PharmCRM.API.Controllers
{
    [ApiController]
    [Route("api/v1/[controller]")]
    public class InventarioController : ControllerBase
    {
        private readonly Supabase.Client _supabaseClient;

        public InventarioController(Supabase.Client supabaseClient)
        {
            _supabaseClient = supabaseClient;
        }

        [HttpGet("alertas-vencimiento")]
        public async Task<IActionResult> ObtenerAlertas()
        {
            try
            {
                var response = await _supabaseClient.From<AlertaVencimiento>()
                    .Order("dias_restantes", Postgrest.Constants.Ordering.Ascending)
                    .Get();

                // Traemos el historial de ajustes para cruzar datos
                var ajustesResponse = await _supabaseClient.From<AjusteInventario>().Get();
                var todosAjustes = ajustesResponse.Models;

                // [NEW] Traemos las ventas y detalles para calcular ventas reales por lote
                var responseVentas = await _supabaseClient.From<Venta>().Get();
                var ventasActivasIds = responseVentas.Models
                    .Where(v => v.SiatEstado != "ANULADA")
                    .Select(v => v.Id)
                    .ToList();

                var responseDetalles = await _supabaseClient.From<VentaDetalle>().Get();
                var todosDetalles = responseDetalles.Models;
                var detallesActivos = todosDetalles.Where(d => ventasActivasIds.Contains(d.VentaId)).ToList();

                var alertas = response.Models.Select(a =>
                {
                    // Filtramos los ajustes que le pertenecen solo a este lote
                    var ajustesDelLote = todosAjustes.Where(x => x.LoteId == a.LoteId).ToList();

                    // Sumamos devoluciones (positivos) y mermas (negativos)
                    var devueltos = ajustesDelLote.Where(x => x.CantidadVariacion > 0).Sum(x => x.CantidadVariacion);
                    var mermas = ajustesDelLote.Where(x => x.CantidadVariacion < 0).Sum(x => Math.Abs(x.CantidadVariacion));

                    // [NEW] Calcular unidades vendidas activas de este lote
                    var unidadesVendidas = detallesActivos.Where(x => x.LoteId == a.LoteId).Sum(x => x.Cantidad);

                    return new
                    {
                        loteId = a.LoteId,
                        producto = a.ProductoNombre,
                        stock = a.Stock,
                        fechaVencimiento = a.FechaVencimiento.ToString("yyyy-MM-dd"),
                        diasRestantes = a.DiasRestantes,
                        estado = a.DiasRestantes < 0 ? "VENCIDO" :
                                 a.DiasRestantes <= 30 ? "CRÍTICO" :
                                 a.DiasRestantes <= 90 ? "ADVERTENCIA" : "SEGURO",
                        devueltos = devueltos,
                        mermas = mermas,
                        ventas = unidadesVendidas // [NEW] Campo de ventas por lote
                    };
                }).ToList();

                return Ok(alertas);
            }
            catch (Exception ex) { return StatusCode(500, $"Error: {ex.Message}"); }
        }

        [HttpGet("productos")]
        public async Task<IActionResult> ObtenerProductos()
        {
            try
            {
                var response = await _supabaseClient.From<Producto>().Get();
                var responseCategorias = await _supabaseClient.From<Categoria>().Get();
                var categorias = responseCategorias.Models;

                var list = response.Models.Select(p =>
                {
                    var categoria = p.CategoriaId != null ? categorias.FirstOrDefault(c => c.Id == p.CategoriaId) : null;
                    var markup = p.PrecioCompra > 0
                        ? Math.Round(((p.PrecioVenta - p.PrecioCompra) / p.PrecioCompra) * 100, 2)
                        : 0m;
                    return new
                    {
                        Id = p.Id,
                        Sku = p.Sku,
                        CodigoBarras = p.CodigoBarras,
                        NombreComercial = p.NombreComercial,
                        NombreGenerico = p.NombreGenerico,
                        Concentracion = p.Concentracion,
                        Presentacion = p.Presentacion,
                        PrecioVenta = p.PrecioVenta,
                        PrecioCompra = p.PrecioCompra,
                        MarkupPorcentaje = markup,
                        FechaActualizacionPrecio = p.FechaActualizacionPrecio,
                        StockMinimo = p.StockMinimo,
                        Controlado = p.Controlado,
                        FotoUrl = p.FotoUrl,
                        CategoriaId = p.CategoriaId,
                        CategoriaNombre = categoria?.Nombre,
                        CategoriaIcono = categoria?.Icono,
                        Marca = p.Marca,
                        Distribuidor = p.Distribuidor,
                        PaisOrigen = p.PaisOrigen,
                        RegistroSanitario = p.RegistroSanitario,
                        Composicion = p.Composicion
                    };
                }).OrderBy(p => p.NombreComercial).ToList();
                return Ok(list);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { Error = $"Error C#: {ex.Message}" });
            }
        }

        [HttpPut("editar-producto/{id}")]
        public async Task<IActionResult> EditarProducto(string id, [FromBody] CrearProductoRequest request)
        {
            try
            {
                var response = await _supabaseClient.From<Producto>().Filter("id", Postgrest.Constants.Operator.Equals, id).Get();
                var producto = response.Models.FirstOrDefault();
                if (producto == null) return NotFound(new { Error = "El producto no existe." });

                producto.Sku = request.Sku.Trim();
                producto.CodigoBarras = string.IsNullOrWhiteSpace(request.CodigoBarras) ? null : request.CodigoBarras.Trim();
                producto.NombreComercial = request.NombreComercial.Trim();
                producto.NombreGenerico = string.IsNullOrWhiteSpace(request.NombreGenerico) ? null : request.NombreGenerico.Trim();
                producto.Concentracion = string.IsNullOrWhiteSpace(request.Concentracion) ? null : request.Concentracion.Trim();
                producto.Presentacion = string.IsNullOrWhiteSpace(request.Presentacion) ? null : request.Presentacion.Trim();
                producto.PrecioVenta = request.PrecioVenta;
                producto.StockMinimo = request.StockMinimo;
                producto.Controlado = request.Controlado;
                producto.CategoriaId = string.IsNullOrWhiteSpace(request.CategoriaId) ? null : request.CategoriaId;
                producto.Marca = string.IsNullOrWhiteSpace(request.Marca) ? null : request.Marca.Trim();
                producto.Distribuidor = string.IsNullOrWhiteSpace(request.Distribuidor) ? null : request.Distribuidor.Trim();
                producto.PaisOrigen = string.IsNullOrWhiteSpace(request.PaisOrigen) ? null : request.PaisOrigen.Trim();
                producto.RegistroSanitario = string.IsNullOrWhiteSpace(request.RegistroSanitario) ? null : request.RegistroSanitario.Trim();
                producto.Composicion = string.IsNullOrWhiteSpace(request.Composicion) ? null : request.Composicion.Trim();
                producto.PrecioCompra = request.PrecioCompra;
                producto.FechaActualizacionPrecio = request.FechaActualizacionPrecio ?? DateTime.UtcNow;

                await _supabaseClient.From<Producto>().Update(producto);
                return Ok(new { Mensaje = "Producto actualizado con éxito." });
            }
            catch (Exception ex)
            {
                if (ex.Message.Contains("23505") || ex.Message.Contains("duplicate key") || (ex.InnerException != null && (ex.InnerException.Message.Contains("23505") || ex.InnerException.Message.Contains("duplicate key"))))
                {
                    return BadRequest(new { Error = "Favor introducir un valor que no sea repetido. El código de barras o SKU ya está registrado." });
                }
                return StatusCode(500, new { Error = $"Error C#: {ex.Message}" });
            }
        }

        [HttpDelete("eliminar-producto/{id}")]
        public async Task<IActionResult> EliminarProducto(string id)
        {
            try
            {
                var response = await _supabaseClient.From<Producto>().Filter("id", Postgrest.Constants.Operator.Equals, id).Get();
                var producto = response.Models.FirstOrDefault();
                if (producto == null) return NotFound(new { Error = "El producto no existe." });

                await _supabaseClient.From<Producto>().Delete(producto);
                return Ok(new { Mensaje = "Producto eliminado con éxito." });
            }
            catch (Exception ex)
            {
                if (ex.Message.Contains("violates foreign key constraint") || (ex.InnerException != null && ex.InnerException.Message.Contains("violates foreign key constraint")))
                {
                    return BadRequest(new { Error = "No se puede eliminar el producto porque tiene lotes o transacciones de venta asociadas en el sistema." });
                }
                return StatusCode(500, new { Error = $"Error al eliminar el producto: {ex.Message}" });
            }
        }

        [HttpGet("productos-lookup")]
        public async Task<IActionResult> ObtenerProductosLookup()
        {
            var response = await _supabaseClient.From<Producto>().Get();
            return Ok(response.Models.Select(p => new { id = p.Id, nombre = p.NombreComercial }).ToList());
        }

        [HttpPost("ingresar-lote")]
        public async Task<IActionResult> IngresarLote([FromBody] IngresoLoteRequest request)
        {
            try
            {
                var nuevoLote = new Lote { ProductoId = request.ProductoId, NumeroLote = request.NumeroLote, FechaVencimiento = DateTime.Parse(request.FechaVencimiento), StockActual = request.Cantidad, CostoUnitario = request.CostoUnitario };
                await _supabaseClient.From<Lote>().Insert(nuevoLote);
                return StatusCode(201, new { Mensaje = "Lote registrado" });
            }
            catch (Exception ex)
            {
                if (ex.Message.Contains("23505") || ex.Message.Contains("duplicate key") || (ex.InnerException != null && (ex.InnerException.Message.Contains("23505") || ex.InnerException.Message.Contains("duplicate key"))))
                {
                    return BadRequest(new { Error = "Favor introducir un valor que no sea repetido. El número de lote ya está registrado para este producto." });
                }
                return StatusCode(500, new { Error = $"Error al registrar el lote: {ex.Message}" });
            }
        }

        [HttpPost("crear-producto")]
        public async Task<IActionResult> CrearProductoMaestro([FromBody] CrearProductoRequest request)
        {
            try
            {
                var nuevoProducto = new Producto { Sku = request.Sku.Trim(), CodigoBarras = string.IsNullOrWhiteSpace(request.CodigoBarras) ? null : request.CodigoBarras.Trim(), NombreComercial = request.NombreComercial.Trim(), NombreGenerico = string.IsNullOrWhiteSpace(request.NombreGenerico) ? null : request.NombreGenerico.Trim(), Concentracion = string.IsNullOrWhiteSpace(request.Concentracion) ? null : request.Concentracion.Trim(), Presentacion = string.IsNullOrWhiteSpace(request.Presentacion) ? null : request.Presentacion.Trim(), PrecioVenta = request.PrecioVenta, StockMinimo = request.StockMinimo, Controlado = request.Controlado, CategoriaId = string.IsNullOrWhiteSpace(request.CategoriaId) ? null : request.CategoriaId, Marca = string.IsNullOrWhiteSpace(request.Marca) ? null : request.Marca.Trim(), Distribuidor = string.IsNullOrWhiteSpace(request.Distribuidor) ? null : request.Distribuidor.Trim(), PaisOrigen = string.IsNullOrWhiteSpace(request.PaisOrigen) ? null : request.PaisOrigen.Trim(), RegistroSanitario = string.IsNullOrWhiteSpace(request.RegistroSanitario) ? null : request.RegistroSanitario.Trim(), Composicion = string.IsNullOrWhiteSpace(request.Composicion) ? null : request.Composicion.Trim(), PrecioCompra = request.PrecioCompra, FechaActualizacionPrecio = request.FechaActualizacionPrecio ?? DateTime.UtcNow };
                var insertado = (await _supabaseClient.From<Producto>().Insert(nuevoProducto)).Models.FirstOrDefault();
                if (insertado == null)
                    return StatusCode(500, new { Error = "No se pudo guardar el producto." });
                return StatusCode(201, new { Mensaje = "Producto maestro añadido", Id = insertado.Id });
            }
            catch (Exception ex)
            {
                if (ex.Message.Contains("23505") || ex.Message.Contains("duplicate key") || (ex.InnerException != null && (ex.InnerException.Message.Contains("23505") || ex.InnerException.Message.Contains("duplicate key"))))
                {
                    return BadRequest(new { Error = "Favor introducir un valor que no sea repetido. El código de barras o SKU ya está registrado." });
                }
                return StatusCode(500, new { Error = $"Error al crear el producto: {ex.Message}" });
            }
        }

        [HttpPost("ajustar-stock")]
        public async Task<IActionResult> AjustarStock([FromBody] AjusteStockRequest request)
        {
            try
            {
                var response = await _supabaseClient.From<Lote>().Filter("id", Postgrest.Constants.Operator.Equals, request.LoteId).Get();
                var lote = response.Models.FirstOrDefault();
                if (lote == null) return NotFound("El lote físico no existe.");

                var nuevoStock = lote.StockActual + request.CantidadVariacion;
                if (nuevoStock < 0) return BadRequest($"Operación denegada. Solo hay {lote.StockActual} en stock.");

                // 1. Actualizamos stock
                lote.StockActual = nuevoStock;
                await _supabaseClient.From<Lote>().Update(lote);

                // 2. Registramos la auditoría inmutable
                var auditoria = new AjusteInventario
                {
                    LoteId = request.LoteId,
                    CantidadVariacion = request.CantidadVariacion,
                    Motivo = request.Motivo,
                    CreatedAt = DateTime.UtcNow
                };
                await _supabaseClient.From<AjusteInventario>().Insert(auditoria);

                return Ok(new { Mensaje = "Ajuste auditado y guardado." });
            }
            catch (Exception ex) { return StatusCode(500, $"Error C#: {ex.Message}"); }
        }

        [HttpPost("actualizar-stock-absoluto")]
        public async Task<IActionResult> ActualizarStockAbsoluto([FromBody] ActualizarStockAbsolutoRequest request)
        {
            try
            {
                var response = await _supabaseClient.From<Lote>().Filter("id", Postgrest.Constants.Operator.Equals, request.LoteId).Get();
                var lote = response.Models.FirstOrDefault();
                if (lote == null) return NotFound(new { Error = "El lote físico no existe." });

                int stockAnterior = lote.StockActual;
                int variacion = request.NuevoStock - stockAnterior;

                if (variacion == 0)
                {
                    return Ok(new { Mensaje = "El stock ya es el especificado." });
                }

                // 1. Actualizamos stock
                lote.StockActual = request.NuevoStock;
                await _supabaseClient.From<Lote>().Update(lote);

                // 2. Registramos la auditoría
                var auditoria = new AjusteInventario
                {
                    LoteId = request.LoteId,
                    CantidadVariacion = variacion,
                    Motivo = $"{request.Motivo} (Ajuste absoluto de {stockAnterior} a {request.NuevoStock})",
                    CreatedAt = DateTime.UtcNow
                };
                await _supabaseClient.From<AjusteInventario>().Insert(auditoria);

                return Ok(new { Mensaje = "Stock absoluto actualizado y auditado.", stockAnterior, nuevoStock = request.NuevoStock });
            }
            catch (Exception ex) { return StatusCode(500, new { Error = $"Error C#: {ex.Message}" }); }
        }
    }

    public class IngresoLoteRequest { public string ProductoId { get; set; } = string.Empty; public string NumeroLote { get; set; } = string.Empty; public string FechaVencimiento { get; set; } = string.Empty; public int Cantidad { get; set; } public decimal CostoUnitario { get; set; } }
    public class CrearProductoRequest { public string Sku { get; set; } = string.Empty; public string CodigoBarras { get; set; } = string.Empty; public string NombreComercial { get; set; } = string.Empty; public string NombreGenerico { get; set; } = string.Empty; public string Concentracion { get; set; } = string.Empty; public string Presentacion { get; set; } = string.Empty; public decimal PrecioVenta { get; set; } public int StockMinimo { get; set; } = 5; public bool Controlado { get; set; } = false; public string? CategoriaId { get; set; } public string? Marca { get; set; } public string? Distribuidor { get; set; } public string? PaisOrigen { get; set; } public string? RegistroSanitario { get; set; } public string? Composicion { get; set; } public decimal PrecioCompra { get; set; } public DateTime? FechaActualizacionPrecio { get; set; } }
    public class AjusteStockRequest { public string LoteId { get; set; } = string.Empty; public int CantidadVariacion { get; set; } public string Motivo { get; set; } = string.Empty; }
    public class ActualizarStockAbsolutoRequest { public string LoteId { get; set; } = string.Empty; public int NuevoStock { get; set; } public string Motivo { get; set; } = string.Empty; }
}