using Microsoft.AspNetCore.Mvc;
using PharmCRM.Core.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace PharmCRM.API.Controllers
{
    [ApiController]
    [Route("api/v1/[controller]")]
    public class SeguimientosController : ControllerBase
    {
        private readonly Supabase.Client _supabaseClient;

        public SeguimientosController(Supabase.Client supabaseClient)
        {
            _supabaseClient = supabaseClient;
        }

        // GET ?entidadTipo=VISITADOR&entidadId=<id> → historial de un contacto
        // GET ?proximos=true → seguimientos con fecha próxima pendiente
        // GET (sin parámetros) → últimos seguimientos registrados
        [HttpGet]
        public async Task<IActionResult> Obtener([FromQuery] string? entidadTipo, [FromQuery] string? entidadId, [FromQuery] bool proximos = false)
        {
            try
            {
                var query = _supabaseClient.From<Seguimiento>()
                    .Order("fecha", Postgrest.Constants.Ordering.Descending);

                var response = await query.Get();
                var seguimientos = response.Models.ToList();

                if (!string.IsNullOrWhiteSpace(entidadId))
                {
                    seguimientos = seguimientos
                        .Where(s => s.EntidadId == entidadId && (string.IsNullOrWhiteSpace(entidadTipo) || s.EntidadTipo == entidadTipo))
                        .ToList();
                }

                if (proximos)
                {
                    var hoy = DateTime.UtcNow.Date;
                    seguimientos = seguimientos
                        .Where(s => s.ProximoSeguimiento.HasValue && s.ProximoSeguimiento.Value.Date >= hoy)
                        .OrderBy(s => s.ProximoSeguimiento)
                        .Take(20)
                        .ToList();
                }

                var lista = seguimientos
                    .Select(s => new
                    {
                        Id = s.Id,
                        EntidadTipo = s.EntidadTipo,
                        EntidadId = s.EntidadId,
                        Fecha = s.Fecha?.ToString("yyyy-MM-dd"),
                        Tipo = s.Tipo,
                        Asunto = s.Asunto,
                        Notas = s.Notas,
                        Resultado = s.Resultado,
                        ProximoSeguimiento = s.ProximoSeguimiento?.ToString("yyyy-MM-dd")
                    })
                    .ToList();

                return Ok(lista);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { Error = $"Error C#: {ex.Message}" });
            }
        }

        [HttpPost]
        public async Task<IActionResult> Crear([FromBody] SeguimientoRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.EntidadId))
                return BadRequest(new { Error = "Debe indicar el contacto al que corresponde el seguimiento." });

            try
            {
                var seguimiento = new Seguimiento
                {
                    EntidadTipo = string.IsNullOrWhiteSpace(request.EntidadTipo) ? "VISITADOR" : request.EntidadTipo.Trim(),
                    EntidadId = request.EntidadId,
                    Fecha = ParseFecha(request.Fecha) ?? DateTime.UtcNow,
                    Tipo = string.IsNullOrWhiteSpace(request.Tipo) ? "VISITA" : request.Tipo.Trim(),
                    Asunto = string.IsNullOrWhiteSpace(request.Asunto) ? null : request.Asunto.Trim(),
                    Notas = string.IsNullOrWhiteSpace(request.Notas) ? null : request.Notas.Trim(),
                    Resultado = string.IsNullOrWhiteSpace(request.Resultado) ? null : request.Resultado.Trim(),
                    ProximoSeguimiento = ParseFecha(request.ProximoSeguimiento)
                };

                var insertado = (await _supabaseClient.From<Seguimiento>().Insert(seguimiento)).Models.FirstOrDefault();
                return StatusCode(201, new { Mensaje = "Seguimiento registrado correctamente.", Id = insertado?.Id });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { Error = $"Error al registrar el seguimiento: {ex.Message}" });
            }
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> Editar(string id, [FromBody] SeguimientoRequest request)
        {
            try
            {
                var response = await _supabaseClient.From<Seguimiento>()
                    .Filter("id", Postgrest.Constants.Operator.Equals, id)
                    .Get();
                var seguimiento = response.Models.FirstOrDefault();
                if (seguimiento == null)
                    return NotFound(new { Error = "El seguimiento no existe." });

                seguimiento.EntidadTipo = string.IsNullOrWhiteSpace(request.EntidadTipo) ? "VISITADOR" : request.EntidadTipo.Trim();
                seguimiento.EntidadId = request.EntidadId;
                seguimiento.Fecha = ParseFecha(request.Fecha) ?? seguimiento.Fecha ?? DateTime.UtcNow;
                seguimiento.Tipo = string.IsNullOrWhiteSpace(request.Tipo) ? "VISITA" : request.Tipo.Trim();
                seguimiento.Asunto = string.IsNullOrWhiteSpace(request.Asunto) ? null : request.Asunto.Trim();
                seguimiento.Notas = string.IsNullOrWhiteSpace(request.Notas) ? null : request.Notas.Trim();
                seguimiento.Resultado = string.IsNullOrWhiteSpace(request.Resultado) ? null : request.Resultado.Trim();
                seguimiento.ProximoSeguimiento = ParseFecha(request.ProximoSeguimiento);

                await _supabaseClient.From<Seguimiento>().Update(seguimiento);
                return Ok(new { Mensaje = "Seguimiento actualizado correctamente." });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { Error = $"Error al actualizar el seguimiento: {ex.Message}" });
            }
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Eliminar(string id)
        {
            try
            {
                var response = await _supabaseClient.From<Seguimiento>()
                    .Filter("id", Postgrest.Constants.Operator.Equals, id)
                    .Get();
                var seguimiento = response.Models.FirstOrDefault();
                if (seguimiento == null)
                    return NotFound(new { Error = "El seguimiento no existe." });

                await _supabaseClient.From<Seguimiento>().Delete(seguimiento);
                return Ok(new { Mensaje = "Seguimiento eliminado correctamente." });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { Error = $"Error al eliminar el seguimiento: {ex.Message}" });
            }
        }

        private static DateTime? ParseFecha(string? fecha)
        {
            if (string.IsNullOrWhiteSpace(fecha))
                return null;
            return DateTime.TryParse(fecha, out var resultado) ? DateTime.SpecifyKind(resultado, DateTimeKind.Utc) : null;
        }
    }

    public class SeguimientoRequest
    {
        public string? EntidadTipo { get; set; }
        public string EntidadId { get; set; } = string.Empty;
        public string? Fecha { get; set; }
        public string? Tipo { get; set; }
        public string? Asunto { get; set; }
        public string? Notas { get; set; }
        public string? Resultado { get; set; }
        public string? ProximoSeguimiento { get; set; }
    }
}
