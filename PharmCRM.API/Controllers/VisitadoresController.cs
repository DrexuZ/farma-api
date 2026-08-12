using Microsoft.AspNetCore.Mvc;
using PharmCRM.Core.Entities;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace PharmCRM.API.Controllers
{
    [ApiController]
    [Route("api/v1/[controller]")]
    public class VisitadoresController : ControllerBase
    {
        private readonly Supabase.Client _supabaseClient;

        public VisitadoresController(Supabase.Client supabaseClient)
        {
            _supabaseClient = supabaseClient;
        }

        [HttpGet]
        public async Task<IActionResult> ObtenerTodos()
        {
            try
            {
                var response = await _supabaseClient.From<Visitador>()
                    .Order("nombre", Postgrest.Constants.Ordering.Ascending)
                    .Get();

                var lista = response.Models
                    .Select(v => new
                    {
                        Id = v.Id,
                        Nombre = v.Nombre,
                        Empresa = v.Empresa,
                        Telefono = v.Telefono,
                        Email = v.Email,
                        Zona = v.Zona,
                        Activo = v.Activo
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
        public async Task<IActionResult> Crear([FromBody] VisitadorRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Nombre))
                return BadRequest(new { Error = "El nombre del visitador es obligatorio." });

            try
            {
                var visitador = new Visitador
                {
                    Nombre = request.Nombre.Trim(),
                    Empresa = string.IsNullOrWhiteSpace(request.Empresa) ? null : request.Empresa.Trim(),
                    Telefono = string.IsNullOrWhiteSpace(request.Telefono) ? null : request.Telefono.Trim(),
                    Email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim(),
                    Zona = string.IsNullOrWhiteSpace(request.Zona) ? null : request.Zona.Trim(),
                    Activo = request.Activo
                };

                var insertado = (await _supabaseClient.From<Visitador>().Insert(visitador)).Models.FirstOrDefault();
                return StatusCode(201, new { Mensaje = "Visitador creado correctamente.", Id = insertado?.Id });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { Error = $"Error al crear el visitador: {ex.Message}" });
            }
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> Editar(string id, [FromBody] VisitadorRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Nombre))
                return BadRequest(new { Error = "El nombre del visitador es obligatorio." });

            try
            {
                var response = await _supabaseClient.From<Visitador>()
                    .Filter("id", Postgrest.Constants.Operator.Equals, id)
                    .Get();
                var visitador = response.Models.FirstOrDefault();
                if (visitador == null)
                    return NotFound(new { Error = "El visitador no existe." });

                visitador.Nombre = request.Nombre.Trim();
                visitador.Empresa = string.IsNullOrWhiteSpace(request.Empresa) ? null : request.Empresa.Trim();
                visitador.Telefono = string.IsNullOrWhiteSpace(request.Telefono) ? null : request.Telefono.Trim();
                visitador.Email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim();
                visitador.Zona = string.IsNullOrWhiteSpace(request.Zona) ? null : request.Zona.Trim();
                visitador.Activo = request.Activo;

                await _supabaseClient.From<Visitador>().Update(visitador);
                return Ok(new { Mensaje = "Visitador actualizado correctamente." });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { Error = $"Error al actualizar el visitador: {ex.Message}" });
            }
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Eliminar(string id)
        {
            try
            {
                var response = await _supabaseClient.From<Visitador>()
                    .Filter("id", Postgrest.Constants.Operator.Equals, id)
                    .Get();
                var visitador = response.Models.FirstOrDefault();
                if (visitador == null)
                    return NotFound(new { Error = "El visitador no existe." });

                await _supabaseClient.From<Visitador>().Delete(visitador);
                return Ok(new { Mensaje = "Visitador eliminado correctamente." });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { Error = $"Error al eliminar el visitador: {ex.Message}" });
            }
        }
    }

    public class VisitadorRequest
    {
        public string Nombre { get; set; } = string.Empty;
        public string? Empresa { get; set; }
        public string? Telefono { get; set; }
        public string? Email { get; set; }
        public string? Zona { get; set; }
        public bool Activo { get; set; } = true;
    }
}
