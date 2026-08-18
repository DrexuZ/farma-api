using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;
using PharmCRM.Core.Entities;
using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace PharmCRM.API.Controllers
{
    /// <summary>
    /// Autenticación híbrida del ecosistema FarmaNova:
    ///   1) POST /login → usuario + contraseña (emite JWT, devuelve rol y sucursales)
    ///   2) POST /api/v1/Caja/abrir → PIN + fondo inicial (ata la caja a la sucursal elegida)
    /// Los cajeros tienen UNA sucursal fija; los roles altos (SUPER_ADMIN/ADMIN) pueden
    /// tener varias asignaciones vía la tabla usuario_sucursales.
    /// </summary>
    [ApiController]
    [Route("api/v1/[controller]")]
    public class AuthController : ControllerBase
    {
        private readonly Supabase.Client _supabaseClient;
        private readonly IConfiguration _configuracion;

        public AuthController(Supabase.Client supabaseClient, IConfiguration configuracion)
        {
            _supabaseClient = supabaseClient;
            _configuracion = configuracion;
        }

        // ====================================================================
        // POST /api/v1/Auth/login
        // Body: { "username": "admin", "password": "..." }
        // Respuesta: JWT + usuario + rol + sucursales asignadas (para el selector)
        // ====================================================================
        [AllowAnonymous]
        [HttpPost("login")]
        public async Task<IActionResult> Login([FromBody] LoginRequest request)
        {
            try
            {
                var username = request.Username?.Trim().ToLowerInvariant() ?? string.Empty;
                if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(request.Password))
                    return BadRequest(new { Error = "Ingrese usuario y contraseña." });

                // Traemos todos y comparamos en memoria (ILike no acepta string en este SDK)
                var response = await _supabaseClient.From<Usuario>().Get();

                var usuario = response.Models.FirstOrDefault(u =>
                    u.Activo
                    && !string.IsNullOrWhiteSpace(u.Username)
                    && string.Equals(u.Username.Trim(), username, StringComparison.OrdinalIgnoreCase));
                if (usuario == null)
                    return Unauthorized(new { Error = "Usuario o contraseña incorrectos." });

                // Usuarios legacy sin hash: se rechazan hasta que admin les asigne contraseña
                if (string.IsNullOrWhiteSpace(usuario.PasswordHash))
                    return Unauthorized(new { Error = "Este usuario no tiene contraseña configurada. Contacte al administrador." });

                var hash = CalcularSha256(request.Password);
                if (!string.Equals(hash, usuario.PasswordHash.Trim().ToLowerInvariant(), StringComparison.Ordinal))
                    return Unauthorized(new { Error = "Usuario o contraseña incorrectos." });

                // ── Sucursales asignadas ─────────────────────────────────────
                // 1) Asignaciones explícitas (multi-sucursal para roles altos)
                var asignaciones = await _supabaseClient.From<UsuarioSucursal>()
                    .Filter("usuario_id", Postgrest.Constants.Operator.Equals, usuario.Id)
                    .Get();

                var idsSucursales = asignaciones.Models.Select(a => a.SucursalId).ToList();

                // 2) Cajeros: su sucursal fija del perfil
                if (usuario.SucursalId != null && !idsSucursales.Contains(usuario.SucursalId))
                    idsSucursales.Add(usuario.SucursalId);

                var sucursales = new List<object>();
                if (idsSucursales.Count > 0)
                {
                    // Nota: el SDK no acepta bool en Filter(); se filtra Activa en memoria
                    var todas = await _supabaseClient.From<Sucursal>().Get();
                    sucursales = todas.Models
                        .Where(s => s.Activa && idsSucursales.Contains(s.Id))
                        .Select(s => new
                        {
                            id = s.Id,
                            codigo = s.Codigo,
                            nombre = s.Nombre,
                            ciudad = s.Ciudad,
                            departamento = s.Departamento
                        })
                        .Cast<object>()
                        .ToList();
                }

                return Ok(new
                {
                    id = usuario.Id,
                    username = usuario.Username,
                    nombreCompleto = usuario.NombreCompleto,
                    rol = usuario.Rol ?? "CAJERO",
                    sucursales,
                    token = GenerarToken(usuario, idsSucursales),
                    expiraEn = DateTime.UtcNow.AddMinutes(ObtenerExpiracionMinutos())
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { Error = "Error interno de autenticación.", Detalle = ex.Message });
            }
        }

        // ====================================================================
        // POST /api/v1/Auth/asignar-password
        // Solo SUPER_ADMIN (JWT) asigna o resetea la contraseña de un usuario.
        // Body: { usuarioId, nuevaPassword }
        // ====================================================================
        [Authorize(Roles = "SUPER_ADMIN")]
        [HttpPost("asignar-password")]
        public async Task<IActionResult> AsignarPassword([FromBody] AsignarPasswordRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.NuevaPassword) || request.NuevaPassword.Length < 4)
                return BadRequest(new { Error = "La contraseña debe tener al menos 4 caracteres." });

            try
            {
                var response = await _supabaseClient.From<Usuario>()
                    .Filter("id", Postgrest.Constants.Operator.Equals, request.UsuarioId)
                    .Get();
                var usuario = response.Models.FirstOrDefault();
                if (usuario == null)
                    return NotFound(new { Error = "El usuario no existe." });

                usuario.PasswordHash = CalcularSha256(request.NuevaPassword);
                await _supabaseClient.From<Usuario>().Update(usuario);
                return Ok(new { Mensaje = "Contraseña actualizada." });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { Error = $"Error C#: {ex.Message}" });
            }
        }

        // ─── Utilidades ────────────────────────────────────────────────────
        private int ObtenerExpiracionMinutos()
        {
            return int.TryParse(_configuracion["Jwt:ExpiraMinutos"], out var m) && m > 0 ? m : 720;
        }

        /// <summary>Genera el JWT con los claims de identidad, rol y sucursales.</summary>
        private string GenerarToken(Usuario usuario, List<string> idsSucursales)
        {
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, usuario.Id),
                new Claim(ClaimTypes.Name, usuario.Username ?? string.Empty),
                new Claim(ClaimTypes.Role, usuario.Rol ?? "CAJERO"),
                new Claim("nombreCompleto", usuario.NombreCompleto ?? string.Empty)
            };
            if (idsSucursales.Count > 0)
                claims.Add(new Claim("sucursales", string.Join(",", idsSucursales)));

            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_configuracion["Jwt:Key"] ?? string.Empty));
            var credenciales = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

            var token = new JwtSecurityToken(
                issuer: _configuracion["Jwt:Issuer"],
                audience: _configuracion["Jwt:Audience"],
                claims: claims,
                expires: DateTime.UtcNow.AddMinutes(ObtenerExpiracionMinutos()),
                signingCredentials: credenciales);

            return new JwtSecurityTokenHandler().WriteToken(token);
        }

        internal static string CalcularSha256(string texto)
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(texto ?? string.Empty));
            var sb = new StringBuilder(bytes.Length * 2);
            foreach (var b in bytes) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }
    }

    public class LoginRequest
    {
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
    }

    public class AsignarPasswordRequest
    {
        public string UsuarioId { get; set; } = string.Empty;
        public string NuevaPassword { get; set; } = string.Empty;
    }
}