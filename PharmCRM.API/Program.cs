using PharmCRM.Core.Interfaces;
using PharmCRM.Infrastructure.Services;
using Supabase;

var builder = WebApplication.CreateBuilder(args);

// 1. Configurar los Controladores y Swagger (para probar la API visualmente)
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// 2. Configurar el Cliente de Supabase
var supabaseUrl = builder.Configuration["Supabase:Url"] ?? throw new ArgumentNullException("Falta URL de Supabase");
var supabaseKey = builder.Configuration["Supabase:AnonKey"] ?? throw new ArgumentNullException("Falta Key de Supabase");
var supabaseOptions = new SupabaseOptions { AutoConnectRealtime = true };

// Inyectamos Supabase como un Singleton (una sola instancia para toda la app)
builder.Services.AddSingleton(provider => new Supabase.Client(supabaseUrl, supabaseKey, supabaseOptions));

// 3. Inyección de nuestros Servicios (Aquí ocurre la magia de la Arquitectura Limpia)
// Cuando un controlador pida "IFacturacionService", .NET le entregará el "MockFacturacionService"
builder.Services.AddScoped<IFacturacionService, MockFacturacionService>();

// Configurar CORS para permitir peticiones desde React (Vite), NovaSolum y subdominios
builder.Services.AddCors(options =>
{
    options.AddPolicy("PermitirFarmaNova", policy =>
    {
        policy.SetIsOriginAllowed(origin => true)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();
    });
});

var app = builder.Build();

// 4. Configurar el pipeline HTTP
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors("PermitirFarmaNova");  // 🔥 DEBE IR ANTES de UseAuthorization
app.UseHttpsRedirection();
app.UseAuthorization();
app.MapControllers();

app.Run();