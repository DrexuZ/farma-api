using Microsoft.AspNetCore.Mvc;
using PharmCRM.Core.Entities;
using PharmCRM.Core.DTOs;
using System;
using System.Threading.Tasks;
using System.Linq;

namespace PharmCRM.API.Controllers
{
    [ApiController]
    [Route("api/v1/[controller]")]
    public class CajaController : ControllerBase
    {
        private readonly Supabase.Client _supabaseClient;

        public CajaController(Supabase.Client supabaseClient)
        {
            _supabaseClient = supabaseClient;
        }

        // ====================================================================
        // ENDPOINT 1: ABRIR CAJA (POST /api/v1/Caja/abrir)
        // ====================================================================
        [HttpPost("abrir")]
        public async Task<IActionResult> AbrirCaja([FromBody] AbrirCajaRequest request)
        {
            try
            {
                var pinBuscado = request.PinAcceso?.Trim() ?? string.Empty;
                var responseUsuario = await _supabaseClient.From<Usuario>()
                    .Filter("pin_acceso", Postgrest.Constants.Operator.Equals, pinBuscado)
                    .Get();

                var usuario = responseUsuario.Models.FirstOrDefault(u => u.Activo);

                if (usuario == null)
                {
                    return Unauthorized(new { Error = "PIN incorrecto o usuario inactivo." });
                }

                var responseCajaAbierta = await _supabaseClient.From<SesionCaja>()
                    .Filter("usuario_id", Postgrest.Constants.Operator.Equals, usuario.Id)
                    .Filter("estado", Postgrest.Constants.Operator.Equals, "ABIERTA")
                    .Get();

                var cajaExistente = responseCajaAbierta.Models.FirstOrDefault();

                if (cajaExistente != null)
                {
                    return Ok(new
                    {
                        Mensaje = "Sesión recuperada.",
                        SesionId = cajaExistente.Id,
                        Cajero = usuario.NombreCompleto,
                        Rol = usuario.Rol // 🔥 ENVIAMOS EL ROL EN SESIÓN RECUPERADA
                    });
                }

                var nuevaSesion = new SesionCaja
                {
                    UsuarioId = usuario.Id,
                    MontoApertura = request.MontoApertura,
                    Estado = "ABIERTA",
                    CreatedAt = DateTime.UtcNow
                };

                var insertResponse = await _supabaseClient.From<SesionCaja>().Insert(nuevaSesion);
                var sesionCreada = insertResponse.Models.FirstOrDefault();

                if (sesionCreada == null)
                {
                    return StatusCode(500, new { Error = "No se pudo registrar la apertura de caja." });
                }

                // 🔥 ENVIAMOS EL ROL EN NUEVA SESIÓN
                return StatusCode(201, new { Mensaje = "Caja abierta.", SesionId = sesionCreada.Id, Cajero = usuario.NombreCompleto, Rol = usuario.Rol });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { Error = "Error interno al abrir la caja", Detalle = ex.Message });
            }
        }
        // ====================================================================
        // ENDPOINT 2: ARQUEO Y CIERRE DE CAJA (POST /api/v1/Caja/cerrar)
        // ====================================================================
        [HttpPost("cerrar")]
        public async Task<IActionResult> CerrarCaja([FromBody] CerrarCajaRequest request)
        {
            try
            {
                var responseCaja = await _supabaseClient.From<SesionCaja>()
                    .Filter("id", Postgrest.Constants.Operator.Equals, request.SesionId)
                    .Get();

                var caja = responseCaja.Models.FirstOrDefault();
                if (caja == null || caja.Estado != "ABIERTA")
                {
                    return BadRequest("La sesión de caja especificada no existe o ya está cerrada.");
                }

                var responseVentas = await _supabaseClient.From<Venta>()
                    .Filter("sesion_caja_id", Postgrest.Constants.Operator.Equals, request.SesionId)
                    .Get();

                decimal totalVendidoTurno = responseVentas.Models.Sum(v => v.TotalVenta);
                decimal dineroEsperadoTeorico = caja.MontoApertura + totalVendidoTurno;
                decimal balanceDesfase = request.MontoCierreReal - dineroEsperadoTeorico;

                caja.Estado = "CERRADA";
                caja.MontoCierre = request.MontoCierreReal;
                caja.TotalVentas = totalVendidoTurno;
                caja.Desfase = balanceDesfase;
                caja.FechaCierre = DateTime.UtcNow;

                await _supabaseClient.From<SesionCaja>().Update(caja);

                return Ok(new
                {
                    Mensaje = "Caja cerrada de forma segura.",
                    FondoInicial = caja.MontoApertura,
                    VentasRegistradas = totalVendidoTurno,
                    DineroEsperado = dineroEsperadoTeorico,
                    DineroEntregado = request.MontoCierreReal,
                    Desfase = balanceDesfase,
                    Resultado = balanceDesfase == 0 ? "CUADRADO" : balanceDesfase > 0 ? "SOBRANTE" : "FALTANTE"
                });
            }
            catch (Exception ex)
            {
                // 🔥 AQUÍ ESTÁ EL TRUCO: Devolvemos el error en texto puro para que no haya confusiones
                return StatusCode(500, $"Error crítico de BD: {ex.Message} | Trace: {ex.StackTrace}");
            }
        }

        // ====================================================================
        // ENDPOINT 3: CONSULTAR HISTORIAL DE ARQUEOS (GET /api/v1/Caja/historial)
        // ====================================================================
        [HttpGet("historial")]
        public async Task<IActionResult> ObtenerHistorialArqueos()
        {
            try
            {
                var response = await _supabaseClient.From<SesionCaja>()
                    .Filter("estado", Postgrest.Constants.Operator.Equals, "CERRADA")
                    .Order("fecha_cierre", Postgrest.Constants.Ordering.Descending)
                    .Get();

                // 🔴 NUEVO: Vamos a buscar los nombres de los cajeros a la base de datos
                var responseUsuarios = await _supabaseClient.From<Usuario>().Get();
                var usuarios = responseUsuarios.Models;

                var arqueos = response.Models.Select(c =>
                {
                    // Cruzamos el ID del usuario con su nombre real
                    var cajero = usuarios.FirstOrDefault(u => u.Id == c.UsuarioId);

                    return new
                    {
                        SesionId = c.Id,
                        Cajero = cajero?.NombreCompleto ?? "Cajero Desconocido",

                        // Convertimos las fechas a la zona horaria de Bolivia de forma segura para evitar excepciones si están vacías
                        FechaApertura = (c.CreatedAt == DateTime.MinValue || c.CreatedAt.Year < 1900)
                            ? "N/A"
                            : c.CreatedAt.ToUniversalTime().AddHours(-4).ToString("dd/MM/yyyy HH:mm"),
                        FechaCierre = (!c.FechaCierre.HasValue || c.FechaCierre.Value == DateTime.MinValue || c.FechaCierre.Value.Year < 1900)
                            ? "N/A"
                            : c.FechaCierre.Value.ToUniversalTime().AddHours(-4).ToString("dd/MM/yyyy HH:mm"),

                        FondoInicial = c.MontoApertura,
                        Ventas = c.TotalVentas,
                        MontoEntregado = c.MontoCierre,
                        Desfase = c.Desfase,
                        EstadoFinal = c.Desfase == 0 ? "CUADRADO" : c.Desfase > 0 ? "SOBRANTE" : "FALTANTE"
                    };
                }).ToList();

                return Ok(arqueos);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { Error = "Error al consultar el historial de cajas", Detalle = ex.Message });
            }
        }
    }

    public class AbrirCajaRequest
    {
        public string PinAcceso { get; set; } = string.Empty;
        public decimal MontoApertura { get; set; }
    }

    public class CerrarCajaRequest
    {
        public string SesionId { get; set; } = string.Empty;
        public decimal MontoCierreReal { get; set; }
    }
}