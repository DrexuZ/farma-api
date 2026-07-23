using Microsoft.AspNetCore.Mvc;
using PharmCRM.Core.Entities;
using System;
using System.Threading.Tasks;
using System.Linq;

namespace PharmCRM.API.Controllers
{
    [ApiController]
    [Route("api/v1/[controller]")]
    public class ClientesController : ControllerBase
    {
        private readonly Supabase.Client _supabaseClient;

        public ClientesController(Supabase.Client supabaseClient)
        {
            _supabaseClient = supabaseClient;
        }

        // ====================================================================
        // ENDPOINT 1: BUSCAR CLIENTE POR CI/NIT (GET)
        // ====================================================================
        [HttpGet("{ciNit}")]
        public async Task<IActionResult> ObtenerPorCiNit(string ciNit)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(ciNit))
                {
                    return BadRequest(new { Error = "El parámetro CI/NIT no puede estar vacío." });
                }

                var response = await _supabaseClient.From<Cliente>()
                    .Filter("ci_nit", Postgrest.Constants.Operator.Equals, ciNit.Trim())
                    .Get();

                var cliente = response.Models.FirstOrDefault();

                if (cliente == null)
                {
                    return NotFound(new { Encontrado = false, Mensaje = "Cliente no registrado." });
                }

                return Ok(new
                {
                    id = cliente.Id,
                    ciNit = cliente.CiNit,
                    nombreCompleto = cliente.NombreCompleto,
                    telefono = cliente.Telefono,
                    email = cliente.Email,
                    notas = cliente.Notas
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { Error = "Error al buscar el cliente", Detalle = ex.Message });
            }
        }

        // ====================================================================
        // ENDPOINT 2: REGISTRAR NUEVO CLIENTE (POST) - BLINDADO
        // ====================================================================
        [HttpPost]
        public async Task<IActionResult> RegistrarCliente([FromBody] Cliente nuevoCliente)
        {
            try
            {
                // 1. Validaciones de seguridad anti-crashes
                if (nuevoCliente == null)
                {
                    return BadRequest(new { Error = "El cuerpo de la solicitud está vacío." });
                }

                if (string.IsNullOrWhiteSpace(nuevoCliente.CiNit) || string.IsNullOrWhiteSpace(nuevoCliente.NombreCompleto))
                {
                    return BadRequest(new { Error = "El CI/NIT y el Nombre Completo son obligatorios." });
                }

                // 2. Limpieza de datos (Evitar errores por espacios accidentales del cajero)
                nuevoCliente.CiNit = nuevoCliente.CiNit.Trim();
                nuevoCliente.NombreCompleto = nuevoCliente.NombreCompleto.Trim();
                nuevoCliente.Telefono = string.IsNullOrWhiteSpace(nuevoCliente.Telefono) ? null : nuevoCliente.Telefono.Trim();
                nuevoCliente.Email = string.IsNullOrWhiteSpace(nuevoCliente.Email) ? null : nuevoCliente.Email.Trim();

                // 3. Verificación de duplicados
                var existenteResponse = await _supabaseClient.From<Cliente>()
                    .Filter("ci_nit", Postgrest.Constants.Operator.Equals, nuevoCliente.CiNit)
                    .Get();

                if (existenteResponse.Models.Any())
                {
                    return BadRequest(new { Error = "El número de CI/NIT ya se encuentra registrado." });
                }

                // 4. Inserción segura
                var insertarResponse = await _supabaseClient.From<Cliente>().Insert(nuevoCliente);
                var clienteGuardado = insertarResponse.Models.FirstOrDefault();

                if (clienteGuardado == null)
                {
                    return StatusCode(500, new { Error = "No se pudo guardar el cliente en la base de datos." });
                }

                return StatusCode(201, new
                {
                    id = clienteGuardado.Id,
                    ciNit = clienteGuardado.CiNit,
                    nombreCompleto = clienteGuardado.NombreCompleto
                });
            }
            catch (Exception ex)
            {
                // Atrapamos la excepción y mostramos el error real en la consola de React
                return StatusCode(500, new
                {
                    Error = "Excepción interna al registrar el cliente",
                    Detalle = ex.Message,
                    Rastro = ex.StackTrace
                });
            }
        }

        // ====================================================================
        // ENDPOINT 3: OBTENER HISTORIAL DE COMPRAS (GET)
        // ====================================================================
        [HttpGet("{clienteId}/historial")]
        public async Task<IActionResult> ObtenerHistorial(string clienteId)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(clienteId))
                {
                    return BadRequest(new { Error = "ID de cliente inválido." });
                }

                var response = await _supabaseClient.From<Venta>()
                    .Filter("cliente_id", Postgrest.Constants.Operator.Equals, clienteId)
                    .Limit(5)
                    .Get();

                var ventas = response.Models;

                var historial = ventas.Select(v => new
                {
                    id = v.Id,
                    total = v.TotalVenta,
                    tipoPago = v.TipoPago,
                    siatEstado = v.SiatEstado,
                    fecha = v.CreatedAt
                }).ToList();

                return Ok(historial);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { Error = "Error al obtener el historial", Detalle = ex.Message });
            }
        }
    }
}