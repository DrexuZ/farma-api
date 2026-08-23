using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.IdentityModel.Tokens;
using PharmCRM.Core.Interfaces;
using PharmCRM.Infrastructure.Services;
using Supabase;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

// En desarrollo, permite cargar claves reales via "dotnet user-secrets" sin exponerlas en el repo.
if (builder.Environment.IsDevelopment())
    builder.Configuration.AddUserSecrets<Program>();

// 1. Configurar los Controladores y Swagger (para probar la API visualmente)
//    Filtro global: TODA la API exige token JWT salvo los endpoints marcados [AllowAnonymous].
builder.Services.AddControllers(options =>
{
    var politica = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
    options.Filters.Add(new AuthorizeFilter(politica));
});
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// 2. Autenticación JWT (emisión en Auth/login, validación en el resto)
var jwtKey = builder.Configuration["Jwt:Key"]
    ?? throw new InvalidOperationException("Falta Jwt:Key. Defínela con user-secrets o env var Jwt__Key.");
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidateAudience = true,
            ValidAudience = builder.Configuration["Jwt:Audience"],
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(2)
        };
    });
builder.Services.AddAuthorization();

// 2. Configurar el Cliente de Supabase
// Las claves se leen de variables de entorno (Supabase__Url / Supabase__AnonKey),
// user-secrets o appsettings.json. Nunca versionar claves reales en el repo.
var supabaseUrl = builder.Configuration["Supabase:Url"];
var supabaseKey = builder.Configuration["Supabase:AnonKey"];

if (string.IsNullOrWhiteSpace(supabaseUrl) || string.IsNullOrWhiteSpace(supabaseKey))
    throw new InvalidOperationException(
        "Faltan las claves de Supabase. Defínelas con variables de entorno (Supabase__Url y Supabase__AnonKey) " +
        "o ejecutando: dotnet user-secrets set \"Supabase:AnonKey\" \"<tu clave>\" desde la carpeta PharmCRM.API.");

var supabaseOptions = new SupabaseOptions { AutoConnectRealtime = true };

// Inyectamos Supabase como un Singleton (una sola instancia para toda la app)
builder.Services.AddSingleton(provider => new Supabase.Client(supabaseUrl, supabaseKey, supabaseOptions));

// 3. Inyección de nuestros Servicios (Aquí ocurre la magia de la Arquitectura Limpia)
// Cuando un controlador pida "IFacturacionService", .NET le entregará el "MockFacturacionService"
builder.Services.AddScoped<IFacturacionService, MockFacturacionService>();

// Configurar CORS: solo el frontend de desarrollo (localhost) y los
// subdominios https de novasolum.cloud (producción). Sin AllowCredentials:
// la autenticación va por cabecera Bearer, no por cookies.
static bool EsOrigenPermitido(string? origin)
{
    if (string.IsNullOrWhiteSpace(origin)) return false;
    if (origin.StartsWith("http://localhost", StringComparison.OrdinalIgnoreCase)) return true;
    return Uri.TryCreate(origin, UriKind.Absolute, out var uri)
        && uri.Scheme == "https"
        && uri.Host.EndsWith(".novasolum.cloud", StringComparison.OrdinalIgnoreCase);
}

builder.Services.AddCors(options =>
{
    options.AddPolicy("PermitirFarmaNova", policy =>
    {
        policy.SetIsOriginAllowed(EsOrigenPermitido)
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});

var app = builder.Build();

// 4. Configurar el pipeline HTTP
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors("PermitirFarmaNova");  // 🔥 DEBE IR ANTES de UseAuthentication/UseAuthorization
app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();

// Health check público para keep-alive (db_awake) y monitoreo externo.
// Los minimal APIs no heredan el AuthorizeFilter registrado para controladores,
// por lo que este endpoint es anónimo por diseño (solo reporta estado, sin datos).
app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "PharmCRM.API", time = DateTime.UtcNow }));

app.MapControllers();

app.Run();