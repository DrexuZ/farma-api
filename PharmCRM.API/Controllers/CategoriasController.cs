using Microsoft.AspNetCore.Mvc;
using PharmCRM.Core.Entities;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace PharmCRM.API.Controllers
{
    [ApiController]
    [Route("api/v1/[controller]")]
    public class CategoriasController : ControllerBase
    {
        private readonly Supabase.Client _supabaseClient;

        public CategoriasController(Supabase.Client supabaseClient)
        {
            _supabaseClient = supabaseClient;
        }

        [HttpGet]
        public async Task<IActionResult> ObtenerTodas()
        {
            try
            {
                var response = await _supabaseClient.From<Categoria>()
                    .Order("orden", Postgrest.Constants.Ordering.Ascending)
                    .Get();

                var lista = response.Models
                    .OrderBy(c => c.Orden)
                    .Select(c => new
                    {
                        Id = c.Id,
                        Nombre = c.Nombre,
                        Icono = c.Icono,
                        Orden = c.Orden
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
        public async Task<IActionResult> Crear([FromBody] CategoriaRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Nombre))
                return BadRequest(new { Error = "El nombre de la categoría es obligatorio." });

            try
            {
                var categoria = new Categoria
                {
                    Nombre = request.Nombre.Trim(),
                    Icono = string.IsNullOrWhiteSpace(request.Icono) ? "🏷️" : request.Icono.Trim(),
                    Orden = request.Orden
                };

                var insertada = (await _supabaseClient.From<Categoria>().Insert(categoria)).Models.FirstOrDefault();
                return StatusCode(201, new
                {
                    Mensaje = "Categoría creada correctamente.",
                    Id = insertada?.Id,
                    Nombre = insertada?.Nombre,
                    Icono = insertada?.Icono,
                    Orden = insertada?.Orden
                });
            }
            catch (Exception ex)
            {
                if (ex.Message.Contains("23505") || ex.Message.Contains("duplicate key")
                    || (ex.InnerException != null && (ex.InnerException.Message.Contains("23505") || ex.InnerException.Message.Contains("duplicate key"))))
                {
                    return BadRequest(new { Error = "Ya existe una categoría con ese nombre." });
                }
                return StatusCode(500, new { Error = $"Error al crear la categoría: {ex.Message}" });
            }
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> Editar(string id, [FromBody] CategoriaRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Nombre))
                return BadRequest(new { Error = "El nombre de la categoría es obligatorio." });

            try
            {
                var response = await _supabaseClient.From<Categoria>()
                    .Filter("id", Postgrest.Constants.Operator.Equals, id)
                    .Get();
                var categoria = response.Models.FirstOrDefault();
                if (categoria == null)
                    return NotFound(new { Error = "La categoría no existe." });

                categoria.Nombre = request.Nombre.Trim();
                categoria.Icono = string.IsNullOrWhiteSpace(request.Icono) ? "🏷️" : request.Icono.Trim();
                categoria.Orden = request.Orden;

                await _supabaseClient.From<Categoria>().Update(categoria);
                return Ok(new { Mensaje = "Categoría actualizada correctamente." });
            }
            catch (Exception ex)
            {
                if (ex.Message.Contains("23505") || ex.Message.Contains("duplicate key")
                    || (ex.InnerException != null && (ex.InnerException.Message.Contains("23505") || ex.InnerException.Message.Contains("duplicate key"))))
                {
                    return BadRequest(new { Error = "Ya existe una categoría con ese nombre." });
                }
                return StatusCode(500, new { Error = $"Error al actualizar la categoría: {ex.Message}" });
            }
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Eliminar(string id)
        {
            try
            {
                // Protección: no se puede eliminar una categoría con productos asignados
                var productosAsignados = await _supabaseClient.From<Producto>()
                    .Filter("categoria_id", Postgrest.Constants.Operator.Equals, id)
                    .Get();
                if (productosAsignados.Models.Any())
                    return BadRequest(new { Error = "No se puede eliminar la categoría porque tiene productos asignados. Reasigna o elimina esos productos primero." });

                var response = await _supabaseClient.From<Categoria>()
                    .Filter("id", Postgrest.Constants.Operator.Equals, id)
                    .Get();
                var categoria = response.Models.FirstOrDefault();
                if (categoria == null)
                    return NotFound(new { Error = "La categoría no existe." });

                await _supabaseClient.From<Categoria>().Delete(categoria);
                return Ok(new { Mensaje = "Categoría eliminada correctamente." });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { Error = $"Error al eliminar la categoría: {ex.Message}" });
            }
        }
    }

    public class CategoriaRequest
    {
        public string Nombre { get; set; } = string.Empty;
        public string? Icono { get; set; }
        public int Orden { get; set; } = 0;
    }
}
