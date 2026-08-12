using Microsoft.AspNetCore.Mvc;
using PharmCRM.Core.Entities;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace PharmCRM.API.Controllers
{
    [ApiController]
    [Route("api/v1/[controller]")]
    public class ProveedoresMedicosController : ControllerBase
    {
        private readonly Supabase.Client _supabaseClient;

        public ProveedoresMedicosController(Supabase.Client supabaseClient)
        {
            _supabaseClient = supabaseClient;
        }

        [HttpGet]
        public async Task<IActionResult> ObtenerTodos()
        {
            try
            {
                var response = await _supabaseClient.From<ProveedorMedico>()
                    .Order("nombre", Postgrest.Constants.Ordering.Ascending)
                    .Get();

                var lista = response.Models
                    .Select(p => new
                    {
                        Id = p.Id,
                        Nombre = p.Nombre,
                        Tipo = p.Tipo,
                        ContactoPrincipal = p.ContactoPrincipal,
                        Telefono = p.Telefono,
                        Email = p.Email,
                        Direccion = p.Direccion,
                        Activo = p.Activo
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
        public async Task<IActionResult> Crear([FromBody] ProveedorRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Nombre))
                return BadRequest(new { Error = "El nombre del proveedor es obligatorio." });

            try
            {
                var proveedor = new ProveedorMedico
                {
                    Nombre = request.Nombre.Trim(),
                    Tipo = string.IsNullOrWhiteSpace(request.Tipo) ? null : request.Tipo.Trim(),
                    ContactoPrincipal = string.IsNullOrWhiteSpace(request.ContactoPrincipal) ? null : request.ContactoPrincipal.Trim(),
                    Telefono = string.IsNullOrWhiteSpace(request.Telefono) ? null : request.Telefono.Trim(),
                    Email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim(),
                    Direccion = string.IsNullOrWhiteSpace(request.Direccion) ? null : request.Direccion.Trim(),
                    Activo = request.Activo
                };

                var insertado = (await _supabaseClient.From<ProveedorMedico>().Insert(proveedor)).Models.FirstOrDefault();
                return StatusCode(201, new { Mensaje = "Proveedor creado correctamente.", Id = insertado?.Id });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { Error = $"Error al crear el proveedor: {ex.Message}" });
            }
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> Editar(string id, [FromBody] ProveedorRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Nombre))
                return BadRequest(new { Error = "El nombre del proveedor es obligatorio." });

            try
            {
                var response = await _supabaseClient.From<ProveedorMedico>()
                    .Filter("id", Postgrest.Constants.Operator.Equals, id)
                    .Get();
                var proveedor = response.Models.FirstOrDefault();
                if (proveedor == null)
                    return NotFound(new { Error = "El proveedor no existe." });

                proveedor.Nombre = request.Nombre.Trim();
                proveedor.Tipo = string.IsNullOrWhiteSpace(request.Tipo) ? null : request.Tipo.Trim();
                proveedor.ContactoPrincipal = string.IsNullOrWhiteSpace(request.ContactoPrincipal) ? null : request.ContactoPrincipal.Trim();
                proveedor.Telefono = string.IsNullOrWhiteSpace(request.Telefono) ? null : request.Telefono.Trim();
                proveedor.Email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim();
                proveedor.Direccion = string.IsNullOrWhiteSpace(request.Direccion) ? null : request.Direccion.Trim();
                proveedor.Activo = request.Activo;

                await _supabaseClient.From<ProveedorMedico>().Update(proveedor);
                return Ok(new { Mensaje = "Proveedor actualizado correctamente." });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { Error = $"Error al actualizar el proveedor: {ex.Message}" });
            }
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Eliminar(string id)
        {
            try
            {
                var response = await _supabaseClient.From<ProveedorMedico>()
                    .Filter("id", Postgrest.Constants.Operator.Equals, id)
                    .Get();
                var proveedor = response.Models.FirstOrDefault();
                if (proveedor == null)
                    return NotFound(new { Error = "El proveedor no existe." });

                await _supabaseClient.From<ProveedorMedico>().Delete(proveedor);
                return Ok(new { Mensaje = "Proveedor eliminado correctamente." });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { Error = $"Error al eliminar el proveedor: {ex.Message}" });
            }
        }
    }

    public class ProveedorRequest
    {
        public string Nombre { get; set; } = string.Empty;
        public string? Tipo { get; set; }
        public string? ContactoPrincipal { get; set; }
        public string? Telefono { get; set; }
        public string? Email { get; set; }
        public string? Direccion { get; set; }
        public bool Activo { get; set; } = true;
    }
}
