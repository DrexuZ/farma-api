using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PharmCRM.Core.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Text.Json;
using System.IO;
using System.Net.Http;

namespace PharmCRM.API.Controllers
{
    /// <summary>
    /// Diccionario de Medicamentos (catálogo maestro AGEMED).
    /// Lectura abierta para el POS; los productos se "adoptan" al inventario
    /// local de cada sucursal con su costo/precio, sin volver a capturar datos.
    /// Nota: las consultas de listado van DIRECTAS a PostgREST (ilike indexado),
    /// porque el SDK supabase-csharp no acepta bool/ILike-string en Filter().
    /// </summary>
    [ApiController]
    [Route("api/v1/[controller]")]
    public class MedicamentosController : ControllerBase
    {
        private readonly Supabase.Client _supabaseClient;
        private readonly IConfiguration _configuracion;

        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };

        // Clave de autorización ADMIN (configurable por entorno/secret).
        // Si no está configurada, la escritura del diccionario queda bloqueada.
        public const string ClaveAutorizacionConfig = "DiccionarioAdministrativo:ClaveAdmin";

        public MedicamentosController(Supabase.Client supabaseClient, IConfiguration configuracion)
        {
            _supabaseClient = supabaseClient;
            _configuracion = configuracion;
        }

        private string ObtenerClaveAdmin()
        {
            return _configuracion.GetSection("DiccionarioAdministrativo")["ClaveAdmin"] ?? string.Empty;
        }

        // ─── Acceso REST directo a PostgREST para listados del diccionario ────
        private (string url, string key) DatosSupabase()
        {
            var url = (_configuracion["Supabase:Url"] ?? string.Empty).TrimEnd('/');
            var key = _configuracion["Supabase:AnonKey"] ?? string.Empty;
            return (url, key);
        }

        private async Task<JsonElement?> ConsultarRestAsync(string queryString)
        {
            var (url, key) = DatosSupabase();
            using var req = new HttpRequestMessage(HttpMethod.Get, $"{url}/rest/v1/medicamentos_maestros?{queryString}");
            req.Headers.Add("apikey", key);
            req.Headers.Add("Authorization", $"Bearer {key}");
            using var resp = await Http.SendAsync(req);
            if (!resp.IsSuccessStatusCode) return null;
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            return doc.RootElement.Clone();
        }

        /// <summary>Verifica que la clave de autorización admin sea correcta.</summary>
        private bool Autorizado(string? clave, out string error)
        {
            error = string.Empty;
            var claveEsperada = ObtenerClaveAdmin();
            if (string.IsNullOrWhiteSpace(claveEsperada))
            {
                error = "La clave de administración del diccionario no está configurada en el servidor.";
                return false;
            }
            if (string.IsNullOrWhiteSpace(clave) || !clave.Equals(claveEsperada, StringComparison.Ordinal))
            {
                error = "Clave de autorización inválida.";
                return false;
            }
            return true;
        }

        /// <summary>
        /// GET /api/v1/Medicamentos?q=paracetamol&pais=BOLIVIA&controlado=false&origen=NN&limit=50
        /// Búsqueda con borrado de tildes en nombre comercial/genérico/laboratorio.
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> Buscar([FromQuery] string? q, [FromQuery] string? pais,
            [FromQuery] string? controlado, [FromQuery] string? origen, [FromQuery] int limit = 50)
        {
            try
            {
                var tope = Math.Min(Math.Max(limit, 1), 200);
                var partes = new List<string> { "select=*" };

                if (!string.IsNullOrWhiteSpace(q))
                {
                    var patron = Uri.EscapeDataString($"*{q.Trim()}*");
                    // Busca en nombre comercial, genérico y laboratorio (ilike = ignora mayúsculas)
                    partes.Add($"or=(nombre_comercial.ilike.{patron},nombre_generico.ilike.{patron},laboratorio_fabricante.ilike.{patron})");
                }
                if (!string.IsNullOrWhiteSpace(pais))
                    partes.Add($"pais_origen=eq.{Uri.EscapeDataString(pais.Trim())}");
                if (!string.IsNullOrWhiteSpace(origen))
                    partes.Add($"codigo_registro=eq.{Uri.EscapeDataString(origen.Trim().ToUpperInvariant())}");
                if (bool.TryParse(controlado, out var esControlado))
                    partes.Add($"es_controlado=eq.{esControlado.ToString().ToLowerInvariant()}");

                partes.Add($"order=nombre_comercial.asc");
                partes.Add($"limit={tope}");

                var raiz = await ConsultarRestAsync(string.Join("&", partes));
                if (raiz == null || raiz.Value.ValueKind != JsonValueKind.Array)
                    return StatusCode(502, new { Error = "No se pudo consultar el diccionario en Supabase." });

                var lista = raiz.Value.EnumerateArray().Select(ProyectarMedicamento).ToList();
                return Ok(lista);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { Error = $"Error C#: {ex.Message}" });
            }
        }

        /// <summary>Convierte un elemento JSON de la BD al formato camelCase del frontend.</summary>
        private static object ProyectarMedicamento(JsonElement m)
        {
            string? Str(string campo) => m.TryGetProperty(campo, out var v) && v.ValueKind != JsonValueKind.Null ? v.GetString() : null;
            int? Entero(string campo) => m.TryGetProperty(campo, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : null;
            bool Bool(string campo) => m.TryGetProperty(campo, out var v) && v.ValueKind == JsonValueKind.True;

            return new
            {
                id = Str("id"),
                codigoRegistro = Str("codigo_registro"),
                numeroRegistro = Entero("numero_registro"),
                fechaRegistro = Str("fecha_registro"),
                nombreComercial = Str("nombre_comercial"),
                nombreGenerico = Str("nombre_generico"),
                formaFarmaceutica = Str("forma_farmaceutica"),
                concentracion = Str("concentracion"),
                laboratorioFabricante = Str("laboratorio_fabricante"),
                paisOrigen = Str("pais_origen"),
                empresaImportadora = Str("empresa_importadora"),
                presentacionEnvase = Str("presentacion_envase"),
                tipoVenta = Str("tipo_venta"),
                esControlado = Bool("es_controlado")
            };
        }

        /// <summary>
        /// GET /api/v1/Medicamentos/filtros
        /// Valores disponibles de países de origen para el select del buscador.
        /// </summary>
        [HttpGet("filtros")]
        public async Task<IActionResult> ObtenerFiltros()
        {
            try
            {
                // Solo la columna pais_origen (barato). Supabase limita cada request a
                // 1000 filas (db-max-rows), así que se pagina por offset hasta cubrir todo.
                var paises = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
                const int pagina = 1000;

                for (int offset = 0; offset < 15000; offset += pagina)
                {
                    var raiz = await ConsultarRestAsync($"select=pais_origen&pais_origen=not.is.null&limit={pagina}&offset={offset}");
                    if (raiz == null || raiz.Value.ValueKind != JsonValueKind.Array) break;

                    foreach (var fila in raiz.Value.EnumerateArray())
                    {
                        if (fila.TryGetProperty("pais_origen", out var v) && v.ValueKind == JsonValueKind.String)
                        {
                            var pais = v.GetString()?.Trim();
                            if (!string.IsNullOrWhiteSpace(pais) && pais != "/")
                                paises.Add(pais);
                        }
                    }

                    if (raiz.Value.GetArrayLength() < pagina) break; // última página
                }

                return Ok(new { paises = paises.ToList() });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { Error = $"Error C#: {ex.Message}" });
            }
        }

        /// <summary>
        /// GET /api/v1/Medicamentos/existe?nombre=...&numeroRegistro=...
        /// Verifica en el diccionario si el medicamento ya está registrado (evita duplicar).
        /// </summary>
        [HttpGet("existe")]
        public async Task<IActionResult> Existe([FromQuery] string? nombre, [FromQuery] string? numeroRegistro)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(nombre) && string.IsNullOrWhiteSpace(numeroRegistro))
                    return BadRequest(new { Error = "Indique nombre o número de registro." });

                var partes = new List<string> { "select=nombre_comercial,nombre_generico,numero_registro", "limit=5" };
                if (!string.IsNullOrWhiteSpace(numeroRegistro))
                    partes.Add($"numero_registro=eq.{Uri.EscapeDataString(numeroRegistro.Trim())}");
                else
                    partes.Add($"nombre_comercial=ilike.{Uri.EscapeDataString(nombre!.Trim())}");

                var raiz = await ConsultarRestAsync(string.Join("&", partes));
                if (raiz != null && raiz.Value.ValueKind == JsonValueKind.Array && raiz.Value.GetArrayLength() > 0)
                {
                    var primero = raiz.Value[0];
                    var nombreComercial = primero.TryGetProperty("nombre_comercial", out var n) ? n.GetString() : null;
                    return Ok(new { existe = true, medicamento = nombreComercial });
                }

                return Ok(new { existe = false });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { Error = $"Error C#: {ex.Message}" });
            }
        }

        /// <summary>
        /// POST /api/v1/Medicamentos/adoptar
        /// Crea (o actualiza) el producto en la tabla productos a partir de una entrada
        /// del diccionario, asignándolo a UNA sucursal. Requiere JWT con rol
        /// SUPER_ADMIN o ADMIN. El SUPER_ADMIN autoriza con su rol; el ADMIN debe
        /// presentar la clave de la cadena.
        /// Body: { medicamentoId, sucursalId, claveAutorizacion?, precioCompra, margenPorcentaje?, redondear? }
        /// </summary>
        [Authorize(Roles = "SUPER_ADMIN,ADMIN")]
        [HttpPost("adoptar")]
        public async Task<IActionResult> AdoptarAlInventario([FromBody] AdoptarMedicamentoRequest request)
        {
            // El SUPER_ADMIN (rol máximo) autoriza con su rol; el ADMIN debe presentar la clave de la cadena.
            if (!User.IsInRole("SUPER_ADMIN"))
            {
                if (!Autorizado(request.ClaveAutorizacion, out var errorClave))
                    return StatusCode(403, new { Error = errorClave });
            }

            if (string.IsNullOrWhiteSpace(request.MedicamentoId))
                return BadRequest(new { Error = "Debe seleccionar un medicamento del diccionario." });
            if (string.IsNullOrWhiteSpace(request.SucursalId))
                return BadRequest(new { Error = "Debe indicar la sucursal destino." });

            try
            {
                // 1) Obtener el medicamento del diccionario
                var medResponse = await _supabaseClient.From<MedicamentoMaestro>()
                    .Filter("id", Postgrest.Constants.Operator.Equals, request.MedicamentoId)
                    .Get();
                var medicamento = medResponse.Models.FirstOrDefault();
                if (medicamento == null)
                    return NotFound(new { Error = "El medicamento del diccionario no existe." });

                // 2) Validar sucursal
                var sucResponse = await _supabaseClient.From<Sucursal>()
                    .Filter("id", Postgrest.Constants.Operator.Equals, request.SucursalId)
                    .Get();
                if (sucResponse.Models.FirstOrDefault() == null)
                    return BadRequest(new { Error = "La sucursal indicada no existe." });

                // 3) Calcular precio de venta con markup 33.33% (por defecto)
                var marcador = request.MargenPorcentaje > 0 ? request.MargenPorcentaje : 33.33m;
                var precioVenta = request.PrecioCompra * (1 + marcador / 100m);
                if (request.Redondear)
                    precioVenta = Math.Ceiling(precioVenta);

                // 4) Buscar si el producto ya existe (mismo nombre + sucursal)
                var existentes = await _supabaseClient.From<Producto>().Get();
                var yaExiste = existentes.Models.FirstOrDefault(p =>
                    p.SucursalId == request.SucursalId
                    && !string.IsNullOrWhiteSpace(p.NombreComercial)
                    && string.Equals(Normalizar(p.NombreComercial), Normalizar(medicamento.NombreComercial), StringComparison.OrdinalIgnoreCase)
                    && string.Equals(Normalizar(p.Marca ?? ""), Normalizar(medicamento.LaboratorioFabricante ?? ""), StringComparison.OrdinalIgnoreCase));

                if (yaExiste != null)
                {
                    yaExiste.PrecioCompra = request.PrecioCompra;
                    yaExiste.PrecioVenta = precioVenta;
                    yaExiste.FechaActualizacionPrecio = DateTime.UtcNow;
                    await _supabaseClient.From<Producto>().Update(yaExiste);
                    return Ok(new { Mensaje = "Producto actualizado en el inventario de la sucursal.", Id = yaExiste.Id });
                }

                var nuevo = new Producto
                {
                    Sku = medicamento.NumeroRegistro?.ToString() ?? Guid.NewGuid().ToString("N").Substring(0, 8),
                    CodigoBarras = null,
                    NombreComercial = medicamento.NombreComercial,
                    NombreGenerico = medicamento.NombreGenerico,
                    Concentracion = medicamento.Concentracion,
                    Presentacion = medicamento.PresentacionEnvase,
                    PrecioCompra = request.PrecioCompra,
                    PrecioVenta = precioVenta,
                    FechaActualizacionPrecio = DateTime.UtcNow,
                    StockMinimo = request.StockMinimo > 0 ? request.StockMinimo : 5,
                    Controlado = medicamento.EsControlado,
                    Marca = medicamento.LaboratorioFabricante,
                    Distribuidor = medicamento.EmpresaImportadora,
                    PaisOrigen = medicamento.PaisOrigen,
                    Composicion = null,
                    SucursalId = request.SucursalId
                };

                var insertado = (await _supabaseClient.From<Producto>().Insert(nuevo)).Models.FirstOrDefault();
                if (insertado == null)
                    return StatusCode(500, new { Error = "No se pudo crear el producto." });

                return StatusCode(201, new
                {
                    Mensaje = "Medicamento adoptado al inventario de la sucursal.",
                    Id = insertado.Id,
                    PrecioCompra = request.PrecioCompra,
                    PrecioVenta = precioVenta,
                    Utilidad = Math.Round(precioVenta - request.PrecioCompra, 2),
                    MarkupPorcentaje = request.PrecioCompra > 0 ? Math.Round(((precioVenta - request.PrecioCompra) / request.PrecioCompra) * 100, 2) : 0
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { Error = $"Error C#: {ex.Message}" });
            }
        }

        /// <summary>GET /api/v1/Medicamentos/sucursales · Lista de sucursales activas.</summary>
        [HttpGet("sucursales")]
        public async Task<IActionResult> ObtenerSucursales()
        {
            try
            {
                // Nota: el SDK no acepta bool en Filter(); Activa se filtra en memoria
                var response = await _supabaseClient.From<Sucursal>()
                    .Order("nombre", Postgrest.Constants.Ordering.Ascending)
                    .Get();
                return Ok(response.Models
                    .Where(s => s.Activa)
                    .Select(s => new
                    {
                        id = s.Id,
                        codigo = s.Codigo,
                        nombre = s.Nombre,
                        ciudad = s.Ciudad,
                        departamento = s.Departamento
                    }));
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { Error = $"Error C#: {ex.Message}" });
            }
        }

        // ─── Normalización de texto (quita tildes y pasa a minúsculas) ─────────
        private static string Normalizar(string? texto)
        {
            if (string.IsNullOrWhiteSpace(texto)) return string.Empty;
            return new string(texto
                .ToLowerInvariant()
                .Normalize(System.Text.NormalizationForm.FormD)
                .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
                .ToArray());
        }
    }

    public class AdoptarMedicamentoRequest
    {
        public string MedicamentoId { get; set; } = string.Empty;
        public string SucursalId { get; set; } = string.Empty;
        public string ClaveAutorizacion { get; set; } = string.Empty;
        public decimal PrecioCompra { get; set; }
        public decimal MargenPorcentaje { get; set; } = 33.33m;
        public bool Redondear { get; set; } = true;
        public int StockMinimo { get; set; } = 5;
    }
}