using TAIH_ExpedienteClinico.Web;

// Frontend del módulo Expediente Clínico: sitio en Bootstrap 5 (wwwroot) que consume la API (puerto 5104).
//
// Con Seguridad configurada (Seguridad:Url y SEG_CLIENT_SECRET) el usuario inicia sesión en Seguridad (SSO, contrato
// v1.3): los tokens se quedan en este servidor y el navegador solo tiene una cookie HttpOnly. Las llamadas a /api pasan
// por aquí, que les agrega el token. Sin Seguridad configurada, se pega un token de pruebas (solo en memoria).
var builder = WebApplication.CreateBuilder(args);
if (builder.Configuration["SEG_CLIENT_SECRET"] is { Length: > 0 } secreto)
{
    builder.Configuration["Seguridad:ClientSecret"] = secreto;
}

var sso = builder.Configuration.GetSection(SsoOpciones.Seccion).Get<SsoOpciones>() ?? new SsoOpciones();
if (sso.Activo)
{
    builder.Services.AgregarSesionSeguridad(sso);
}

var app = builder.Build();

var configuracion = ConfiguracionNavegador.Crear(app.Configuration, sso.Activo);
app.MapGet("/config.js", () => Results.Text(configuracion, "text/javascript; charset=utf-8"));
app.MapGet("/health", () => Results.Text("OK"));

app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = contexto => contexto.Context.Response.Headers.CacheControl = "no-cache"
});

if (sso.Activo)
{
    app.UseAuthentication();
    app.UseAuthorization();
    app.MapearSesionSeguridad(app.Configuration["ApiInterna"] ?? "http://localhost:5104");
}

app.Run();
