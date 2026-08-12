using Microsoft.AspNetCore.Mvc;
using PharmCRM.Core.Entities;
using System;
using System.Threading.Tasks;
using System.Linq;

namespace PharmCRM.API.Controllers
{
    [ApiController]
    [Route("api/v1/[controller]")]
    public class ReportesController : ControllerBase
    {
        private readonly Supabase.Client _supabaseClient;
        public ReportesController(Supabase.Client supabaseClient) { _supabaseClient = supabaseClient; }

        [HttpGet("dashboard")]
        public async Task<IActionResult> ObtenerDashboard()
        {
            try
            {
                var responseVentas = await _supabaseClient.From<Venta>()
                    .Order("created_at", Postgrest.Constants.Ordering.Descending)
                    .Get();
                var ventas = responseVentas.Models;

                // 🔴 Filtrar las ventas que no estén anuladas para los KPIs
                var ventasActivas = ventas.Where(v => v.SiatEstado != "ANULADA").ToList();

                var responseAjustes = await _supabaseClient.From<AjusteInventario>()
                    .Order("created_at", Postgrest.Constants.Ordering.Descending)
                    .Get();
                var ajustes = responseAjustes.Models;

                var totalIngresos = ventasActivas.Sum(v => v.TotalVenta);
                var totalTransacciones = ventasActivas.Count;
                var ticketPromedio = totalTransacciones > 0 ? totalIngresos / totalTransacciones : 0;

                var totalMermas = ajustes.Where(a => a.CantidadVariacion < 0).Sum(a => Math.Abs(a.CantidadVariacion));
                var totalDevoluciones = ajustes.Where(a => a.CantidadVariacion > 0).Sum(a => a.CantidadVariacion);

                var ventasPorMetodo = ventasActivas.GroupBy(v => v.TipoPago)
                    .Select(g => new { Metodo = g.Key ?? "OTRO", Monto = g.Sum(v => v.TotalVenta), Cantidad = g.Count(), Porcentaje = totalIngresos > 0 ? Math.Round((g.Sum(v => v.TotalVenta) / totalIngresos) * 100, 1) : 0 })
                    .OrderByDescending(m => m.Monto).ToList();

                // Tomamos las primeras 4 ventas activas y formateamos la fecha de manera segura
                var ventasRecientes = ventasActivas.Take(4)
                    .Select(v => new
                    {
                        Cliente = v.ClienteNombre,
                        Monto = v.TotalVenta,
                        Metodo = v.TipoPago,
                        // Formateo seguro para evitar excepciones con fecha por defecto
                        Fecha = (v.CreatedAt == DateTime.MinValue || v.CreatedAt.Year < 1900) 
                            ? "N/A" 
                            : v.CreatedAt.ToUniversalTime().AddHours(-4).ToString("dd/MM HH:mm")
                    }).ToList();

                // Tomamos los primeros 4 ajustes y formateamos la fecha de manera segura
                var ajustesRecientes = ajustes.Take(4)
                    .Select(a => new
                    {
                        Motivo = a.Motivo,
                        Cantidad = a.CantidadVariacion,
                        Fecha = (a.CreatedAt == DateTime.MinValue || a.CreatedAt.Year < 1900)
                            ? "N/A"
                            : a.CreatedAt.ToUniversalTime().AddHours(-4).ToString("dd/MM HH:mm")
                    }).ToList();

                // 🔴 Cálculo de Valorización de Inventario y Rentabilidad
                var responseProductos = await _supabaseClient.From<Producto>().Get();
                var productos = responseProductos.Models;

                var responseLotes = await _supabaseClient.From<Lote>()
                    .Filter("stock_actual", Postgrest.Constants.Operator.GreaterThan, 0)
                    .Get();
                var lotes = responseLotes.Models;

                decimal costoTotalInventario = 0;
                decimal valorVentaTotalInventario = 0;

                foreach (var l in lotes)
                {
                    var prod = productos.FirstOrDefault(p => p.Id == l.ProductoId);
                    if (prod != null)
                    {
                        costoTotalInventario += (l.StockActual * prod.PrecioCompra);
                        valorVentaTotalInventario += (l.StockActual * prod.PrecioVenta);
                    }
                }

                decimal utilidadPotencial = valorVentaTotalInventario - costoTotalInventario;
                decimal margenPromedioInventario = valorVentaTotalInventario > 0 ? Math.Round((utilidadPotencial / valorVentaTotalInventario) * 100, 1) : 0;

                return Ok(new
                {
                    kpis = new { totalIngresos, totalTransacciones, ticketPromedio, totalMermas, totalDevoluciones },
                    finanzasInventario = new { costoTotalInventario, valorVentaTotalInventario, utilidadPotencial, margenPromedioInventario },
                    metodosPago = ventasPorMetodo,
                    ventasRecientes,
                    ajustesRecientes
                });
            }
            catch (Exception ex) { return StatusCode(500, $"Error: {ex.Message}"); }
        }
    }
}