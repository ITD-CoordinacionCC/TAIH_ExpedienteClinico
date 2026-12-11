using System.Text.Json;

// Frontend del módulo Expediente Clínico: sitio estático en Bootstrap 5 (wwwroot) que consume la API (puerto 5104).
// No guarda datos ni secretos: el token vive solo en la memoria de la pestaña y se manda como Bearer a la API.
var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

// URL de la API para el navegador. Vacía = mismo host que la página, puerto 5104 (sirve igual en localhost o en la red local).
var apiBaseUrl = builder.Configuration["ApiBaseUrl"] ?? string.Empty;
var configuracion = "window.EXP_CONFIG = " + JsonSerializer.Serialize(new
{
    apiBaseUrl,
    puertoApi = builder.Configuration.GetValue("PuertoApi", 5104)
}) + ";";

app.MapGet("/config.js", () => Results.Text(configuracion, "text/javascript; charset=utf-8"));
app.MapGet("/health", () => Results.Text("OK"));

app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = contexto => contexto.Context.Response.Headers.CacheControl = "no-cache"
});

app.Run();
