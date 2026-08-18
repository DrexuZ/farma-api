using Microsoft.AspNetCore.Mvc;
using PharmCRM.Core.Entities;
using PharmCRM.Core.Interfaces;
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
    public class VentasController : ControllerBase
    {
        private readonly Supabase.Client _supabaseClient;
        private readonly IFacturacionService _facturacionService;

        public VentasController(Supabase.Client supabaseClient, IFacturacionService facturacionService)
        {
            _supabaseClient = supabaseClient;
            _facturacionService = facturacionService;
        }

        // ─── Utilidad: sucursales permitidas desde el claim JWT ────────────
        private List<string> SucursalesPermitidas()
        {
            var rol = User.FindFirst(ClaimTypes.Role)?.Value ?? "CAJERO";
            if (rol == "SUPER_ADMIN") return new List<string>(); // vacío = todas
            return (User.FindFirst("sucursales")?.Value ?? "")
                .Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
        }

        private bool TieneAccesoASucursal(string? sucursalId, List<string> permitidas)
        {
            if (permitidas.Count == 0) return true; // SUPER_ADMIN
            return sucursalId != null && permitidas.Contains(sucursalId);
        }

        [HttpGet("historial")]
        public async Task<IActionResult> ObtenerHistorialVentas()
        {
            try
            {
                // 🔒 Multi-sucursal: CAJERO/ADMIN solo ven sus sucursales; SUPER_ADMIN todas
                var permitidas = SucursalesPermitidas();

                // Le damos la orden estricta a Supabase de ordenar desde el motor SQL
                var response = await _supabaseClient.From<Venta>()
                    .Order("created_at", Postgrest.Constants.Ordering.Descending)
                    .Limit(1000) // Límite amplio para permitir exportaciones mensuales ricas en datos
                    .Get();

                var ventas = response.Models
                    .Where(v => TieneAccesoASucursal(v.SucursalId, permitidas))
                    .Select(v => new
                    {
                        id = v.Id,
                        cliente = string.IsNullOrWhiteSpace(v.ClienteNombre) ? "Consumidor Final" : v.ClienteNombre,
                        nit = string.IsNullOrWhiteSpace(v.ClienteNitCi) ? "0" : v.ClienteNitCi,
                        total = v.TotalVenta,
                        metodo = v.TipoPago,
                        estadoSiat = v.SiatEstado ?? "PENDIENTE",
                        esFacturada = v.EsFacturada,
                        cuf = v.SiatCuf ?? "",
                        // Forzamos UTC y restamos exactamente 4 horas para el historial y el Excel
                        fecha = v.CreatedAt.ToUniversalTime().AddHours(-4).ToString("yyyy-MM-dd HH:mm:ss")
                    }).ToList();

                return Ok(ventas);
            }
            catch (Exception ex) { return StatusCode(500, new { Error = "Error al consultar el historial de ventas.", Detalle = ex.Message }); }
        }

        [Authorize(Roles = "ADMIN,SUPER_ADMIN")]
        [HttpPut("{id}")]
        public async Task<IActionResult> EditarVenta(string id, [FromBody] EditarVentaRequest request)
        {
            try
            {
                var response = await _supabaseClient.From<Venta>().Filter("id", Postgrest.Constants.Operator.Equals, id).Get();
                var venta = response.Models.FirstOrDefault();
                if (venta == null) return NotFound(new { Error = "La venta no existe." });

                // 🔒 El admin solo puede editar ventas de sus sucursales
                if (!TieneAccesoASucursal(venta.SucursalId, SucursalesPermitidas()))
                    return StatusCode(403, new { Error = "No tiene acceso a la sucursal de esa venta." });

                if (venta.SiatEstado == "ANULADA") return BadRequest(new { Error = "No se puede editar una venta anulada." });

                venta.ClienteNombre = request.ClienteNombre.Trim();
                venta.ClienteNitCi = request.ClienteNitCi.Trim();
                venta.TipoPago = request.TipoPago.Trim();

                await _supabaseClient.From<Venta>().Update(venta);
                return Ok(new { Mensaje = "Venta actualizada con éxito." });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { Error = $"Error al editar la venta: {ex.Message}" });
            }
        }

        [Authorize(Roles = "ADMIN,SUPER_ADMIN")]
        [HttpPost("anular/{id}")]
        public async Task<IActionResult> AnularVenta(string id, [FromBody] AnularVentaRequest request)
        {
            try
            {
                // 1. Obtener la venta
                var response = await _supabaseClient.From<Venta>().Filter("id", Postgrest.Constants.Operator.Equals, id).Get();
                var venta = response.Models.FirstOrDefault();
                if (venta == null) return NotFound(new { Error = "La venta no existe." });

                // 🔒 El admin solo puede anular ventas de sus sucursales
                if (!TieneAccesoASucursal(venta.SucursalId, SucursalesPermitidas()))
                    return StatusCode(403, new { Error = "No tiene acceso a la sucursal de esa venta." });

                if (venta.SiatEstado == "ANULADA") return BadRequest(new { Error = "La venta ya está anulada." });

                // 2. Anular factura en el SIAT si está facturada
                if (venta.EsFacturada && !string.IsNullOrEmpty(venta.SiatCuf))
                {
                    await _facturacionService.AnularFacturaAsync(venta.SiatCuf, request.Motivo);
                }

                // 3. Obtener detalles de la venta para restaurar stock
                var responseDetalles = await _supabaseClient.From<VentaDetalle>().Filter("venta_id", Postgrest.Constants.Operator.Equals, id).Get();
                var detalles = responseDetalles.Models;

                // 4. Restaurar stock en cada lote correspondiente y auditar el ajuste
                foreach (var det in detalles)
                {
                    var responseLote = await _supabaseClient.From<Lote>().Filter("id", Postgrest.Constants.Operator.Equals, det.LoteId).Get();
                    var lote = responseLote.Models.FirstOrDefault();
                    if (lote != null)
                    {
                        lote.StockActual += det.Cantidad;
                        await _supabaseClient.From<Lote>().Update(lote);

                        // Crear registro de auditoría en la tabla ajustes_inventario
                        var auditoria = new AjusteInventario
                        {
                            LoteId = det.LoteId,
                            CantidadVariacion = det.Cantidad, // Cantidad en positivo (ingresa al stock)
                            Motivo = $"ANULACIÓN VENTA: {request.Motivo} (Venta ID: {id})",
                            CreatedAt = DateTime.UtcNow
                        };
                        await _supabaseClient.From<AjusteInventario>().Insert(auditoria);
                    }
                }

                // 5. Actualizar el estado de la venta
                venta.SiatEstado = "ANULADA";
                await _supabaseClient.From<Venta>().Update(venta);

                return Ok(new { Mensaje = "Venta anulada correctamente, stock restablecido y movimiento auditado." });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { Error = $"Error al anular la venta: {ex.Message}" });
            }
        }
    }

    public class EditarVentaRequest
    {
        public string ClienteNombre { get; set; } = string.Empty;
        public string ClienteNitCi { get; set; } = string.Empty;
        public string TipoPago { get; set; } = string.Empty;
    }

    public class AnularVentaRequest
    {
        public string Motivo { get; set; } = string.Empty;
    }
}