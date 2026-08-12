using Microsoft.AspNetCore.Mvc;
using PharmCRM.Core.Entities;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

namespace PharmCRM.API.Controllers
{
    [ApiController]
    [Route("api/v1/[controller]")]
    public class ProductosController : ControllerBase
    {
        private const string BucketFotos = "productos-fotos";
        private static readonly string[] ExtensionesPermitidas = { ".jpg", ".jpeg", ".png", ".webp", ".gif" };
        private static readonly string[] ExtensionesImagen = { ".jpg", ".jpeg", ".png", ".webp", ".gif" };
        private const long MaximoBytes = 5 * 1024 * 1024; // 5 MB
        private const int MaximoResultados = 24;

        private static readonly HttpClient HttpClient = CrearHttpClient();
        private readonly Supabase.Client _supabaseClient;
        private readonly IConfiguration _configuracion;

        public ProductosController(Supabase.Client supabaseClient, IConfiguration configuracion)
        {
            _supabaseClient = supabaseClient;
            _configuracion = configuracion;
        }

        private static HttpClient CrearHttpClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("PharmCRM/1.0");
            return client;
        }

        // ====================================================================
        // ENDPOINT 1: BUSCAR IMÁGENES EN INTERNET
        // Fuentes: Brave Search (principal, requiere API key) y CIMA (AEMPS) como respaldo oficial.
        // Google Custom Search queda opcional si se configura su key.
        // ====================================================================
        [HttpGet("buscar-imagenes")]
        public async Task<IActionResult> BuscarImagenes([FromQuery] string q)
        {
            if (string.IsNullOrWhiteSpace(q))
                return BadRequest(new { Error = "Debe indicar un término de búsqueda." });

            try
            {
                var consultas = ConstruirConsultas(q);

                // Brave es la fuente principal (encuentra el medicamento real), CIMA aporta fotos
                // oficiales de respaldo cuando Brave no cubre el cupo. Total máximo 24.
                var topeWeb = MaximoResultados / 3 * 2; // 16
                var topeCima = MaximoResultados - topeWeb; // 8

                // 1. Fotos oficiales de CIMA (AEMPS - España), fuente gratuita sin API key.
                var vistosCima = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var resultadosCima = new List<object>();

                foreach (var consulta in consultas)
                {
                    var imagenes = await ConsultarCima(consulta);
                    foreach (var imagen in imagenes)
                    {
                        if (resultadosCima.Count >= topeCima)
                            break;
                        if (!vistosCima.Add(imagen.Url))
                            continue;

                        resultadosCima.Add(new
                        {
                            titulo = imagen.Titulo,
                            url = imagen.Url,
                            thumbUrl = imagen.Url,
                            extension = imagen.Extension,
                            tamanoBytes = 0,
                            ancho = 0,
                            alto = 0,
                            licencia = (string?)null,
                            fuente = "CIMA · AEMPS (España)"
                        });
                    }

                    if (resultadosCima.Count >= topeCima)
                        break;
                }

                // 2. Búsqueda web que encuentra imágenes del MEDICAMENTO REAL (marca/empaque),
                //    más cercanas al producto que se vende. Brave primero y Google de relleno.
                var vistosWeb = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var resultadosWeb = new List<object>();

                if (!string.IsNullOrWhiteSpace(ObtenerClave("BraveApiKey")))
                {
                    var imagenes = await ConsultarBrave(q);
                    foreach (var imagen in imagenes)
                    {
                        if (resultadosWeb.Count >= topeWeb)
                            break;
                        if (!vistosWeb.Add(imagen.Url))
                            continue;

                        resultadosWeb.Add(new
                        {
                            titulo = imagen.Titulo,
                            url = imagen.Url,
                            thumbUrl = imagen.ThumbUrl,
                            extension = imagen.Extension,
                            tamanoBytes = 0,
                            ancho = imagen.Ancho,
                            alto = imagen.Alto,
                            licencia = (string?)null,
                            fuente = "Brave Search"
                        });
                    }
                }

                if (resultadosWeb.Count < topeWeb && !string.IsNullOrWhiteSpace(ObtenerClave("GoogleCseKey"))
                    && !string.IsNullOrWhiteSpace(ObtenerClave("GoogleCseId")))
                {
                    var imagenes = await ConsultarGoogle(q);
                    foreach (var imagen in imagenes)
                    {
                        if (resultadosWeb.Count >= topeWeb)
                            break;
                        if (!vistosWeb.Add(imagen.Url))
                            continue;

                        resultadosWeb.Add(new
                        {
                            titulo = imagen.Titulo,
                            url = imagen.Url,
                            thumbUrl = imagen.ThumbUrl,
                            extension = imagen.Extension,
                            tamanoBytes = 0,
                            ancho = imagen.Ancho,
                            alto = imagen.Alto,
                            licencia = (string?)null,
                            fuente = "Google Imágenes"
                        });
                    }
                }

                // 4. Se combinan: primero los resultados de la web (Brave/Google) y luego CIMA como respaldo.
                var resultados = new List<object>(MaximoResultados);
                AgregarSinExceder(resultados, resultadosWeb, MaximoResultados);
                AgregarSinExceder(resultados, resultadosCima, MaximoResultados);

                return Ok(resultados);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { Error = "No se pudieron buscar imágenes.", Detalle = ex.Message });
            }
        }

        private static void AgregarSinExceder(List<object> destino, List<object> origen, int maximo)
        {
            foreach (var item in origen)
            {
                if (destino.Count >= maximo)
                    break;
                destino.Add(item);
            }
        }

        private string ObtenerClave(string nombre)
        {
            // Lectura prevista: "BusquedaImagenes__BraveApiKey" (entorno) o "BusquedaImagenes:BraveApiKey" (appsettings)
            var seccion = _configuracion.GetSection("BusquedaImagenes")[nombre];
            return string.IsNullOrWhiteSpace(seccion) ? string.Empty : seccion.Trim();
        }

        private static List<string> ConstruirConsultas(string q)
        {
            var palabras = new string(q.Where(c => !char.IsPunctuation(c)).ToArray())
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(p => p.Length > 1)
                .Where(p => !p.Any(char.IsDigit))
                .ToList();

            var consultas = new List<string> { q };
            if (palabras.Count >= 4)
                consultas.Add(string.Join(" ", palabras.Take(3)));
            if (palabras.Count >= 3)
                consultas.Add(string.Join(" ", palabras.Take(2)));
            if (palabras.Count >= 2)
                consultas.Add(palabras[0]);

            return consultas.Distinct().ToList();
        }

        private static string ExtraerExtension(string url)
        {
            var ruta = url.Split('?')[0];
            return Path.GetExtension(ruta).ToLowerInvariant();
        }

        // Los resultados web (Brave/Google) suelen ser URLs de CDN sin extensión clara,
        // así que solo se descartan las que claramente apuntan a una página, no a una imagen.
        private static bool EsImagenWebValida(string extension)
        {
            if (string.IsNullOrEmpty(extension))
                return true;

            switch (extension)
            {
                case ".html":
                case ".htm":
                case ".php":
                case ".asp":
                case ".aspx":
                case ".jsp":
                case ".do":
                case ".htmx":
                    return false;
                default:
                    return true;
            }
        }

        // ====================================================================
        // FUENTE ALTERNATIVA 2: CIMA (AEMPS - Agencia Española de Medicamentos)
        // Fotos oficiales gratuitas de medicamentos, sin API key.
        // Endpoint: https://cima.aemps.es/cima/rest/medicamentos?nombre={q}
        // ====================================================================
        private static async Task<List<ResultadoCima>> ConsultarCima(string consulta)
        {
            var resultados = new List<ResultadoCima>();
            try
            {
                var url = "https://cima.aemps.es/cima/rest/medicamentos?nombre=" + Uri.EscapeDataString(consulta);
                var contenido = await HttpClient.GetStringAsync(url);
                using var doc = JsonDocument.Parse(contenido);

                if (!doc.RootElement.TryGetProperty("resultados", out var medicamentos) || medicamentos.ValueKind != JsonValueKind.Array)
                    return resultados;

                foreach (var medicamento in medicamentos.EnumerateArray())
                {
                    var nombre = medicamento.TryGetProperty("nombre", out var n) ? n.GetString() : null;
                    if (string.IsNullOrWhiteSpace(nombre))
                        continue;

                    var dosis = medicamento.TryGetProperty("dosis", out var d) ? d.GetString() : null;
                    var laboratorio = ObtenerLaboratorioCima(medicamento);

                    var titulo = nombre.Trim();
                    if (!string.IsNullOrWhiteSpace(dosis))
                        titulo += " - " + dosis;
                    if (!string.IsNullOrWhiteSpace(laboratorio))
                        titulo += " (" + laboratorio + ")";

                    if (!medicamento.TryGetProperty("fotos", out var fotos) || fotos.ValueKind != JsonValueKind.Array)
                        continue;

                    var fotosObtenidas = 0;
                    // Se prioriza la foto del material (empaque) y luego la forma farmacéutica
                    foreach (var foto in fotos.EnumerateArray()
                        .OrderBy(f => f.TryGetProperty("tipo", out var t) && t.GetString() == "materialas" ? 0 : 1))
                    {
                        if (!foto.TryGetProperty("url", out var u))
                            continue;
                        var urlFoto = u.GetString();
                        if (string.IsNullOrWhiteSpace(urlFoto))
                            continue;

                        var extensionCima = ExtraerExtension(urlFoto);
                        if (!ExtensionesImagen.Contains(extensionCima))
                            continue;

                        resultados.Add(new ResultadoCima(titulo, urlFoto, extensionCima));
                        fotosObtenidas++;
                        if (fotosObtenidas >= 2)
                            break;
                    }
                }
            }
            catch { /* Si CIMA falla, simplemente seguimos con los resultados de Brave/Google */ }

            return resultados;
        }

        private static string? ObtenerLaboratorioCima(JsonElement medicamento)
        {
            if (medicamento.TryGetProperty("labcomercializador", out var comercializador)
                && !string.IsNullOrWhiteSpace(comercializador.GetString()))
                return comercializador.GetString();

            if (medicamento.TryGetProperty("labtitular", out var titular)
                && !string.IsNullOrWhiteSpace(titular.GetString()))
                return titular.GetString();

            return null;
        }

        private sealed record ResultadoCima(
            string Titulo,
            string Url,
            string Extension);

        // ====================================================================
        // FUENTE ALTERNATIVA 3: BRAVE SEARCH (API de imágenes, requiere API key)
        // Plan gratuito: 1.000 peticiones/mes. Docs: https://brave.com/search/api/
        // ====================================================================
        private async Task<List<ResultadoImagenWeb>> ConsultarBrave(string q)
        {
            var resultados = new List<ResultadoImagenWeb>();
            try
            {
                var clave = ObtenerClave("BraveApiKey");
                if (string.IsNullOrWhiteSpace(clave))
                    return resultados;

                var url = "https://api.search.brave.com/res/v1/images/search"
                    + "?q=" + Uri.EscapeDataString(q)
                    + "&count=20";

                using var peticion = new HttpRequestMessage(HttpMethod.Get, url);
                peticion.Headers.Add("X-Subscription-Token", clave);
                peticion.Headers.Add("Accept", "application/json");

                using var respuesta = await HttpClient.SendAsync(peticion);
                if (!respuesta.IsSuccessStatusCode)
                    return resultados;

                var contenido = await respuesta.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(contenido);
                if (!doc.RootElement.TryGetProperty("results", out var items) || items.ValueKind != JsonValueKind.Array)
                    return resultados;

                foreach (var item in items.EnumerateArray())
                {
                    var urlImagen = item.TryGetProperty("url", out var u) ? u.GetString() : null;
                    if (string.IsNullOrWhiteSpace(urlImagen))
                        continue;

                    var titulo = item.TryGetProperty("title", out var t) ? t.GetString() : urlImagen;
                    string? miniatura = null;
                    if (item.TryGetProperty("thumbnail", out var th) && th.ValueKind == JsonValueKind.Object
                        && th.TryGetProperty("src", out var src))
                        miniatura = src.GetString();

                    var ancho = 0;
                    var alto = 0;
                    if (item.TryGetProperty("image", out var img) && img.ValueKind == JsonValueKind.Object
                        && img.TryGetProperty("dimensions", out var dims) && dims.ValueKind == JsonValueKind.Object)
                    {
                        ancho = LeerEntero(dims, "width", ancho);
                        alto = LeerEntero(dims, "height", alto);
                    }

                    var extension = ExtraerExtension(urlImagen);
                    if (!EsImagenWebValida(extension))
                        continue;

                    // Las URLs "url" de Brave apuntan a la página web, no a la imagen;
                    // el thumbnail es la imagen real servida por Brave, así que se usa como imagen principal.
                    var urlEfectiva = string.IsNullOrWhiteSpace(miniatura) ? urlImagen : miniatura;

                    resultados.Add(new ResultadoImagenWeb(
                        string.IsNullOrWhiteSpace(titulo) ? urlImagen : titulo,
                        urlEfectiva,
                        urlEfectiva,
                        extension,
                        ancho,
                        alto));
                }
            }
            catch { /* Si Brave falla, se omite silenciosamente */ }

            return resultados;
        }

        // ====================================================================
        // FUENTE ALTERNATIVA 4: GOOGLE CUSTOM SEARCH (busca imágenes, requiere API key + CSE)
        // Plan gratuito: 100 búsquedas/día. Docs: https://developers.google.com/custom-search/v1/overview
        // ====================================================================
        private async Task<List<ResultadoImagenWeb>> ConsultarGoogle(string q)
        {
            var resultados = new List<ResultadoImagenWeb>();
            try
            {
                var clave = ObtenerClave("GoogleCseKey");
                var motor = ObtenerClave("GoogleCseId");
                if (string.IsNullOrWhiteSpace(clave) || string.IsNullOrWhiteSpace(motor))
                    return resultados;

                var url = "https://www.googleapis.com/customsearch/v1"
                    + "?key=" + Uri.EscapeDataString(clave)
                    + "&cx=" + Uri.EscapeDataString(motor)
                    + "&q=" + Uri.EscapeDataString(q)
                    + "&searchType=image"
                    + "&num=10";

                var contenido = await HttpClient.GetStringAsync(url);
                using var doc = JsonDocument.Parse(contenido);
                if (!doc.RootElement.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
                    return resultados;

                foreach (var item in items.EnumerateArray())
                {
                    var urlImagen = item.TryGetProperty("link", out var u) ? u.GetString() : null;
                    if (string.IsNullOrWhiteSpace(urlImagen))
                        continue;

                    var titulo = item.TryGetProperty("title", out var t) ? t.GetString() : urlImagen;
                    string? miniatura = null;
                    var ancho = 0;
                    var alto = 0;
                    if (item.TryGetProperty("image", out var img) && img.ValueKind == JsonValueKind.Object)
                    {
                        if (img.TryGetProperty("thumbnailLink", out var th))
                            miniatura = th.GetString();
                        ancho = LeerEntero(img, "width", ancho);
                        alto = LeerEntero(img, "height", alto);
                    }

                    var extension = ExtraerExtension(urlImagen);
                    if (!EsImagenWebValida(extension))
                        continue;

                    resultados.Add(new ResultadoImagenWeb(
                        string.IsNullOrWhiteSpace(titulo) ? urlImagen : titulo,
                        urlImagen,
                        string.IsNullOrWhiteSpace(miniatura) ? urlImagen : miniatura,
                        extension,
                        ancho,
                        alto));
                }
            }
            catch { /* Si Google falla, se omite silenciosamente */ }

            return resultados;
        }

        private static int LeerEntero(JsonElement objeto, string propiedad, int valorPorDefecto)
        {
            return objeto.TryGetProperty(propiedad, out var elemento) && elemento.ValueKind == JsonValueKind.Number
                ? elemento.GetInt32()
                : valorPorDefecto;
        }

        private sealed record ResultadoImagenWeb(
            string Titulo,
            string Url,
            string ThumbUrl,
            string Extension,
            int Ancho,
            int Alto);

        // ====================================================================
        // ENDPOINT 2: SUBIR FOTO DESDE LA PC (multipart/form-data)
        // ====================================================================
        [HttpPost("{id}/foto")]
        [RequestSizeLimit(10 * 1024 * 1024)]
        public async Task<IActionResult> SubirFoto(string id, IFormFile archivo)
        {
            if (archivo == null || archivo.Length == 0)
                return BadRequest(new { Error = "Debe adjuntar un archivo de imagen." });

            var extension = Path.GetExtension(archivo.FileName).ToLowerInvariant();
            if (!ExtensionesPermitidas.Contains(extension))
                return BadRequest(new { Error = "Formato no permitido. Usa JPG, PNG, WEBP o GIF." });

            if (archivo.Length > MaximoBytes)
                return BadRequest(new { Error = "La imagen supera el tamaño máximo de 5 MB." });

            using var ms = new MemoryStream();
            await archivo.CopyToAsync(ms);
            var bytes = ms.ToArray();

            return await GuardarFotoEnProducto(id, bytes, extension);
        }

        // ====================================================================
        // ENDPOINT 3: ASIGNAR FOTO DESDE UNA URL DE INTERNET (descarga y guarda en Supabase)
        // ====================================================================
        [HttpPost("{id}/foto-url")]
        public async Task<IActionResult> GuardarFotoDesdeUrl(string id, [FromBody] UrlFotoRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Url))
                return BadRequest(new { Error = "Falta la URL de la imagen." });

            try
            {
                using var respuesta = await HttpClient.GetAsync(request.Url);
                if (!respuesta.IsSuccessStatusCode)
                    return BadRequest(new { Error = "No se pudo descargar la imagen desde esa URL." });

                var contentType = respuesta.Content.Headers.ContentType?.MediaType ?? "";
                if (!contentType.StartsWith("image/"))
                    return BadRequest(new { Error = "La URL no devuelve una imagen válida." });

                var bytes = await respuesta.Content.ReadAsByteArrayAsync();
                if (bytes.Length > MaximoBytes)
                    return BadRequest(new { Error = "La imagen supera el tamaño máximo de 5 MB." });

                var extension = contentType.ToLowerInvariant() switch
                {
                    "image/png" => ".png",
                    "image/webp" => ".webp",
                    "image/gif" => ".gif",
                    _ => ".jpg"
                };

                return await GuardarFotoEnProducto(id, bytes, extension);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { Error = "No se pudo descargar la imagen.", Detalle = ex.Message });
            }
        }

        // ====================================================================
        // ENDPOINT 4: ELIMINAR FOTO DE UN PRODUCTO
        // ====================================================================
        [HttpDelete("{id}/foto")]
        public async Task<IActionResult> EliminarFoto(string id)
        {
            try
            {
                var producto = await ObtenerProducto(id);
                if (producto == null)
                    return NotFound(new { Error = "El producto no existe." });

                var rutaAnterior = ExtraerRutaStorage(producto.FotoUrl);
                if (!string.IsNullOrWhiteSpace(rutaAnterior))
                {
                    try { await _supabaseClient.Storage.From(BucketFotos).Remove(new List<string> { rutaAnterior }); }
                    catch { /* Si el archivo ya no existe, no detenemos el proceso */ }
                }

                producto.FotoUrl = null;
                await _supabaseClient.From<Producto>().Update(producto);

                return Ok(new { Mensaje = "Foto eliminada del producto." });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { Error = "Error al eliminar la foto.", Detalle = ex.Message });
            }
        }

        // ====================================================================
        // ENDPOINT 5: CAMBIAR LA CATEGORÍA DE UN PRODUCTO (edición rápida)
        // ====================================================================
        [HttpPut("{id}/categoria")]
        public async Task<IActionResult> CambiarCategoria(string id, [FromBody] CambiarCategoriaRequest request)
        {
            try
            {
                var producto = await ObtenerProducto(id);
                if (producto == null)
                    return NotFound(new { Error = "El producto no existe." });

                if (string.IsNullOrWhiteSpace(request.CategoriaId))
                {
                    producto.CategoriaId = null;
                }
                else
                {
                    var catResponse = await _supabaseClient.From<Categoria>()
                        .Filter("id", Postgrest.Constants.Operator.Equals, request.CategoriaId)
                        .Get();
                    if (catResponse.Models.FirstOrDefault() == null)
                        return BadRequest(new { Error = "La categoría seleccionada no existe." });

                    producto.CategoriaId = request.CategoriaId;
                }

                await _supabaseClient.From<Producto>().Update(producto);
                return Ok(new { Mensaje = "Categoría actualizada." });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { Error = "Error al cambiar la categoría.", Detalle = ex.Message });
            }
        }

        // ====================================================================
        // AYUDANTES PRIVADOS
        // ====================================================================
        private async Task<Producto?> ObtenerProducto(string id)
        {
            var response = await _supabaseClient.From<Producto>()
                .Filter("id", Postgrest.Constants.Operator.Equals, id)
                .Get();
            return response.Models.FirstOrDefault();
        }

        private async Task<IActionResult> GuardarFotoEnProducto(string productoId, byte[] bytes, string extension)
        {
            try
            {
                var producto = await ObtenerProducto(productoId);
                if (producto == null)
                    return NotFound(new { Error = "El producto no existe." });

                var bucket = _supabaseClient.Storage.From(BucketFotos);
                var rutaNueva = $"productos/{productoId}{extension}";

                var rutaAnterior = ExtraerRutaStorage(producto.FotoUrl);
                if (!string.IsNullOrWhiteSpace(rutaAnterior)
                    && !string.Equals(rutaAnterior, rutaNueva, StringComparison.OrdinalIgnoreCase))
                {
                    try { await bucket.Remove(new List<string> { rutaAnterior }); }
                    catch { /* Si el archivo ya no existe, continuamos con el reemplazo */ }
                }

                await bucket.Upload(bytes, rutaNueva);
                var fotoUrl = bucket.GetPublicUrl(rutaNueva);

                producto.FotoUrl = fotoUrl;
                await _supabaseClient.From<Producto>().Update(producto);

                return Ok(new { Mensaje = "Foto guardada correctamente.", FotoUrl = fotoUrl });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { Error = "Error al guardar la foto.", Detalle = ex.Message });
            }
        }

        private string? ExtraerRutaStorage(string? publicUrl)
        {
            if (string.IsNullOrWhiteSpace(publicUrl))
                return null;

            var marcador = $"/object/public/{BucketFotos}/";
            var indice = publicUrl.IndexOf(marcador, StringComparison.OrdinalIgnoreCase);
            if (indice < 0)
                return null;

            return publicUrl.Substring(indice + marcador.Length);
        }
    }

    public class UrlFotoRequest
    {
        public string Url { get; set; } = string.Empty;
    }

    public class CambiarCategoriaRequest
    {
        public string? CategoriaId { get; set; }
    }
}
