using Microsoft.AspNetCore.Mvc;
using PharmCRM.Core.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;

namespace PharmCRM.API.Controllers
{
    [ApiController]
    [Route("api/v1/[controller]")]
    public class ReportesController : ControllerBase
    {
        private readonly Supabase.Client _supabaseClient;
        public ReportesController(Supabase.Client supabaseClient) { _supabaseClient = supabaseClient; }

        /// <summary>
        /// Trae TODAS las filas de una tabla paginando (PostgREST limita a 1000 por request).
        /// </summary>
        private async Task<List<T>> ObtenerTodo<T>() where T : Postgrest.Models.BaseModel, new()
        {
            var lista = new List<T>();
            int offset = 0;
            while (true)
            {
                var pagina = await _supabaseClient.From<T>().Limit(1000).Offset(offset).Get();
                lista.AddRange(pagina.Models);
                if (pagina.Models.Count < 1000) break;
                offset += 1000;
            }
            return lista;
        }

        /// <summary>Fecha en hora Bolivia (UTC-4) de forma segura.</summary>
        private static DateTime FechaBolivia(DateTime utc)
        {
            if (utc == DateTime.MinValue || utc.Year < 1900) return DateTime.MinValue;
            return utc.ToUniversalTime().AddHours(-4);
        }

        // ====================================================================
        // GET /api/v1/Reportes/dashboard-general?desde=YYYY-MM-DD&hasta=YYYY-MM-DD&sucursalId=?
        // Dashboard gerencial multi-sucursal (SUPER_ADMIN consolidado; ADMIN solo
        // sus sucursales del claim JWT). KPIs + ranking + tendencia + top productos.
        // ====================================================================
        [HttpGet("dashboard-general")]
        public async Task<IActionResult> DashboardGeneral([FromQuery] string? desde, [FromQuery] string? hasta, [FromQuery] string? sucursalId)
        {
            try
            {
                // ── Roles y permisos desde el JWT ────────────────────────────
                var rol = User.FindFirst(ClaimTypes.Role)?.Value ?? "CAJERO";
                var claimSucursales = (User.FindFirst("sucursales")?.Value ?? "")
                    .Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();

                if (rol != "SUPER_ADMIN" && rol != "ADMIN")
                    return StatusCode(403, new { Error = "El dashboard general está disponible solo para administradores." });

                // ── Rango de fechas (default: últimos 30 días) ───────────────
                DateTime Parsear(string? s) => DateTime.TryParse(s, out var f) ? f.Date : DateTime.MinValue;
                var fh = Parsear(hasta);
                if (fh == DateTime.MinValue) fh = DateTime.UtcNow.AddHours(-4).Date;
                var fd = Parsear(desde);
                if (fd == DateTime.MinValue) fd = fh.AddDays(-29);
                if (fd > fh) return BadRequest(new { Error = "La fecha 'desde' no puede ser mayor que 'hasta'." });
                if ((fh - fd).TotalDays > 366) return BadRequest(new { Error = "El rango máximo es de 366 días." });
                var desdeDate = fd;
                var hastaDate = fh;

                // ── Datos base ───────────────────────────────────────────────
                var sucursalesTodas = (await ObtenerTodo<Sucursal>()).Where(s => s.Activa).ToList();
                var permitidas = rol == "SUPER_ADMIN"
                    ? sucursalesTodas
                    : sucursalesTodas.Where(s => claimSucursales.Contains(s.Id)).ToList();

                if (!string.IsNullOrWhiteSpace(sucursalId))
                {
                    if (!permitidas.Any(s => s.Id == sucursalId))
                        return StatusCode(403, new { Error = "No tiene acceso a esa sucursal." });
                    permitidas = permitidas.Where(s => s.Id == sucursalId).ToList();
                }
                var idsPermitidos = permitidas.Select(s => s.Id).ToHashSet();

                var ventas = (await ObtenerTodo<Venta>())
                    .Where(v => v.SiatEstado != "ANULADA" && v.SucursalId != null && idsPermitidos.Contains(v.SucursalId))
                    .ToList();
                var ventasRango = ventas
                    .Where(v => { var f = FechaBolivia(v.CreatedAt); return f != DateTime.MinValue && f.Date >= desdeDate && f.Date <= hastaDate; })
                    .ToList();
                var ventasPorId = ventasRango.ToDictionary(v => v.Id!, v => v);

                var detalles = (await ObtenerTodo<VentaDetalle>())
                    .Where(d => d.VentaId != null && ventasPorId.ContainsKey(d.VentaId))
                    .ToList();
                var lotes = (await ObtenerTodo<Lote>()).ToDictionary(l => l.Id ?? string.Empty);
                var productos = (await ObtenerTodo<Producto>()).ToDictionary(p => p.Id ?? string.Empty);

                // costo unitario vigente del producto por lote (para utilidad)
                decimal CostoProductoPorLote(string? loteId)
                {
                    if (loteId != null && lotes.TryGetValue(loteId, out var l) && l.ProductoId != null
                        && productos.TryGetValue(l.ProductoId, out var p))
                        return p.PrecioCompra;
                    return -1; // desconocido
                }

                // ── KPIs consolidados ────────────────────────────────────────
                var ingresos = ventasRango.Sum(v => v.TotalVenta);
                var transacciones = ventasRango.Count;
                var ticketPromedio = transacciones > 0 ? ingresos / transacciones : 0;

                decimal utilidad = 0, baseMargen = 0;
                foreach (var d in detalles)
                {
                    var precioLinea = d.PrecioUnitario * d.Cantidad;
                    baseMargen += precioLinea;
                    var costo = CostoProductoPorLote(d.LoteId);
                    if (costo >= 0) utilidad += (d.PrecioUnitario - costo) * d.Cantidad;
                }
                var margenPromedio = baseMargen > 0 ? Math.Round(utilidad / baseMargen * 100, 1) : 0;

                // Mermas/devoluciones del rango (ajuste → lote → producto → sucursal)
                var ajustes = (await ObtenerTodo<AjusteInventario>())
                    .Where(a => { var f = FechaBolivia(a.CreatedAt); return f != DateTime.MinValue && f.Date >= desdeDate && f.Date <= hastaDate; })
                    .ToList();
                decimal mermas = 0, devoluciones = 0;
                foreach (var a in ajustes)
                {
                    if (a.LoteId == null || !lotes.TryGetValue(a.LoteId, out var l) || l.ProductoId == null
                        || !productos.TryGetValue(l.ProductoId, out var p) || p.SucursalId == null
                        || !idsPermitidos.Contains(p.SucursalId)) continue;
                    if (a.CantidadVariacion < 0) mermas += Math.Abs(a.CantidadVariacion);
                    else devoluciones += a.CantidadVariacion;
                }

                // Valorización de inventario del alcance
                decimal valorInvCosto = 0, valorInvVenta = 0;
                foreach (var l in lotes.Values)
                {
                    if (l.StockActual <= 0 || l.ProductoId == null || !productos.TryGetValue(l.ProductoId, out var p)
                        || p.SucursalId == null || !idsPermitidos.Contains(p.SucursalId)) continue;
                    valorInvCosto += l.StockActual * p.PrecioCompra;
                    valorInvVenta += l.StockActual * p.PrecioVenta;
                }

                // ── Desglose por sucursal ────────────────────────────────────
                var desglose = permitidas.Select(s =>
                {
                    var vs = ventasRango.Where(v => v.SucursalId == s.Id).ToList();
                    var ing = vs.Sum(v => v.TotalVenta);
                    var idsVentasSuc = vs.Select(v => v.Id!).ToHashSet();
                    decimal util = 0;
                    foreach (var d in detalles.Where(d => idsVentasSuc.Contains(d.VentaId!)))
                    {
                        var costo = CostoProductoPorLote(d.LoteId);
                        if (costo >= 0) util += (d.PrecioUnitario - costo) * d.Cantidad;
                    }
                    return new
                    {
                        id = s.Id,
                        codigo = s.Codigo,
                        nombre = s.Nombre,
                        ciudad = s.Ciudad,
                        ingresos = Math.Round(ing, 2),
                        transacciones = vs.Count,
                        ticketPromedio = vs.Count > 0 ? Math.Round(ing / vs.Count, 2) : 0,
                        utilidad = Math.Round(util, 2),
                        participacion = ingresos > 0 ? Math.Round(ing / ingresos * 100, 1) : 0
                    };
                }).OrderByDescending(x => x.ingresos).ToList();

                // ── Tendencia diaria (rellenando días sin ventas) ────────────
                var tendencia = new List<object>();
                if ((hastaDate - desdeDate).TotalDays <= 120)
                {
                    for (var dia = desdeDate; dia <= hastaDate; dia = dia.AddDays(1))
                    {
                        var delDia = ventasRango.Where(v => FechaBolivia(v.CreatedAt).Date == dia).ToList();
                        tendencia.Add(new
                        {
                            fecha = dia.ToString("dd/MM"),
                            ingresos = Math.Round(delDia.Sum(v => v.TotalVenta), 2),
                            transacciones = delDia.Count
                        });
                    }
                }
                else
                {
                    tendencia = ventasRango
                        .GroupBy(v => new { Año = FechaBolivia(v.CreatedAt).Year, Mes = FechaBolivia(v.CreatedAt).Month })
                        .OrderBy(g => g.Key.Año).ThenBy(g => g.Key.Mes)
                        .Select(g => new
                        {
                            fecha = $"{g.Key.Mes:00}/{g.Key.Año}",
                            ingresos = Math.Round(g.Sum(v => v.TotalVenta), 2),
                            transacciones = g.Count()
                        }).Cast<object>().ToList();
                }

                // ── Métodos de pago ──────────────────────────────────────────
                var metodosPago = ventasRango.GroupBy(v => v.TipoPago ?? "OTRO")
                    .Select(g => new
                    {
                        metodo = g.Key,
                        monto = Math.Round(g.Sum(v => v.TotalVenta), 2),
                        cantidad = g.Count(),
                        porcentaje = ingresos > 0 ? Math.Round(g.Sum(v => v.TotalVenta) / ingresos * 100, 1) : 0
                    }).OrderByDescending(m => m.monto).ToList();

                // ── Top productos ────────────────────────────────────────────
                var topProductos = detalles
                    .GroupBy(d => d.LoteId ?? "")
                    .Select(g =>
                    {
                        var l = g.FirstOrDefault() is { } d0 && lotes.TryGetValue(d0.LoteId ?? "", out var lo) ? lo : null;
                        var prod = l?.ProductoId != null && productos.TryGetValue(l.ProductoId, out var pr) ? pr : null;
                        var cant = g.Sum(x => x.Cantidad);
                        var ing = g.Sum(x => x.PrecioUnitario * x.Cantidad);
                        decimal util = 0;
                        if (prod != null) util = ing - prod.PrecioCompra * cant;
                        return new { nombre = prod?.NombreComercial ?? "Producto eliminado", cantidad = cant, ingresos = Math.Round(ing, 2), utilidad = Math.Round(util, 2) };
                    })
                    .Where(x => x.cantidad > 0)
                    .OrderByDescending(x => x.ingresos).Take(8).ToList();

                // ── Cajas abiertas ahora ─────────────────────────────────────
                var sesiones = (await ObtenerTodo<SesionCaja>()).Where(s => s.Estado == "ABIERTA").ToList();
                var usuarios = (await ObtenerTodo<Usuario>()).ToDictionary(u => u.Id ?? string.Empty, u => u.NombreCompleto ?? "");
                var cajasAbiertas = sesiones
                    .Where(s => s.SucursalId != null && idsPermitidos.Contains(s.SucursalId))
                    .Select(s =>
                    {
                        var suc = permitidas.FirstOrDefault(x => x.Id == s.SucursalId);
                        var ventasTurno = ventas.Where(v => v.SesionCajaId == s.Id).Sum(v => v.TotalVenta);
                        var ap = FechaBolivia(s.CreatedAt);
                        return new
                        {
                            sucursal = suc != null ? $"{suc.Codigo} · {suc.Nombre}" : "—",
                            cajero = s.UsuarioId != null && usuarios.TryGetValue(s.UsuarioId, out var nom) ? nom : "—",
                            apertura = ap != DateTime.MinValue ? ap.ToString("dd/MM HH:mm") : "N/A",
                            fondo = s.MontoApertura,
                            ventasTurno = Math.Round(ventasTurno, 2)
                        };
                    }).ToList();

                return Ok(new
                {
                    rango = new { desde = desdeDate.ToString("yyyy-MM-dd"), hasta = hastaDate.ToString("yyyy-MM-dd"), consolidado = string.IsNullOrWhiteSpace(sucursalId) },
                    alcance = new { rol, sucursales = permitidas.Count },
                    kpis = new
                    {
                        ingresos = Math.Round(ingresos, 2),
                        transacciones,
                        ticketPromedio = Math.Round(ticketPromedio, 2),
                        utilidad = Math.Round(utilidad, 2),
                        margenPromedio,
                        mermas,
                        devoluciones,
                        valorInventarioCosto = Math.Round(valorInvCosto, 2),
                        valorInventarioVenta = Math.Round(valorInvVenta, 2)
                    },
                    sucursalesDisponibles = permitidas.Select(s => new { id = s.Id, codigo = s.Codigo, nombre = s.Nombre, ciudad = s.Ciudad }),
                    sucursales = desglose,
                    tendencia,
                    metodosPago,
                    topProductos,
                    cajasAbiertas
                });
            }
            catch (Exception ex) { return StatusCode(500, new { Error = $"Error: {ex.Message}" }); }
        }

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
                // Valor agregado (markup) sobre el costo, consistente con la política del cliente (33.33%)
                decimal valorAgregadoPromedioInventario = costoTotalInventario > 0 ? Math.Round((utilidadPotencial / costoTotalInventario) * 100, 1) : 0;

                return Ok(new
                {
                    kpis = new { totalIngresos, totalTransacciones, ticketPromedio, totalMermas, totalDevoluciones },
                    finanzasInventario = new { costoTotalInventario, valorVentaTotalInventario, utilidadPotencial, margenPromedioInventario = valorAgregadoPromedioInventario },
                    metodosPago = ventasPorMetodo,
                    ventasRecientes,
                    ajustesRecientes
                });
            }
            catch (Exception ex) { return StatusCode(500, $"Error: {ex.Message}"); }
        }
    }
}