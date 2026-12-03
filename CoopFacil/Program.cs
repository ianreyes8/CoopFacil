using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Localization;

var builder = WebApplication.CreateBuilder(args);

// Archivo local opcional (ignorado por Git) para guardar la clave del correo sin subirla al repositorio.
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true);

// Railway indica el puerto en la variable PORT. En local se usa launchSettings.json.
var puerto = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrWhiteSpace(puerto))
{
    builder.WebHost.UseUrls($"http://0.0.0.0:{puerto}");
}

builder.Services.AddRazorPages(opciones =>
{
    // La raíz del sitio muestra la página principal pública (Index). El inicio de sesión sigue en Default.aspx.
    opciones.Conventions.AddPageRoute("/Index", "");
});

builder.Services.Configure<Microsoft.AspNetCore.Antiforgery.AntiforgeryOptions>(opciones =>
{
    opciones.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? Microsoft.AspNetCore.Http.CookieSecurePolicy.SameAsRequest
        : Microsoft.AspNetCore.Http.CookieSecurePolicy.Always;
});

// Railway termina el HTTPS delante de la aplicación: confiar en sus cabeceras X-Forwarded-*.
builder.Services.Configure<ForwardedHeadersOptions>(opciones =>
{
    opciones.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    opciones.KnownIPNetworks.Clear();
    opciones.KnownProxies.Clear();
});

// Cadena de conexión y configuración de correo (antes vivían en Web.config).
System.Configuration.ConfigurationManager.Inicializar(builder.Configuration);

var app = builder.Build();

// Migra datos existentes y vuelve a cifrar nuevos valores de manera idempotente al arrancar.
CoopFacil.Helpers.MigracionDatosCifrados.Ejecutar();

app.UseForwardedHeaders();

// Errores con una página del sitio (404, 500...) en lugar de la pantalla en blanco del navegador.
// En desarrollo se conserva la página de detalle del error para poder depurar.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.Use(async (context, next) =>
{
    context.Response.OnStarting(() =>
    {
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
        return Task.CompletedTask;
    });
    await next();
});

app.UseStatusCodePagesWithReExecute("/Error", "?codigo={0}");

// Cultura fija para que montos y fechas se interpreten siempre igual,
// sin importar la configuración regional del equipo o del servidor.
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture("en-US"),
    SupportedCultures = [new CultureInfo("en-US")],
    SupportedUICultures = [new CultureInfo("en-US")]
});

app.UseStaticFiles();
app.UseRouting();
app.MapRazorPages();

app.Run();
