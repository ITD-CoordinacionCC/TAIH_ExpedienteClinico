using Scalar.AspNetCore;
using TAIH.Seguridad.SecurityLibrary;
using TAIH_ExpedienteClinico.Api.Comun;
using TAIH_ExpedienteClinico.Application;
using TAIH_ExpedienteClinico.Application.Comun.Seguridad;
using TAIH_ExpedienteClinico.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

// Secretos: nunca en el repositorio (User Secrets en desarrollo; MONGO_CONNECTION_STRING y SEG_CLIENT_SECRET en CI/producción).
ConfiguracionApi.AplicarVariablesDeEntorno(builder.Configuration);

// Librería de Seguridad (14.4): 429, cabeceras de seguridad, CORS y filtro de red. Va antes de la autenticación.
builder.Services.AddTaihProteccion(builder.Configuration);

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IUsuarioActual, UsuarioActualHttp>();
builder.Services.AddAplicacion();
builder.Services.AddInfraestructura(builder.Configuration);
builder.Services.AddAutenticacionSeguridad(builder.Configuration, builder.Environment);
builder.Services.AddControllers().ConErroresDelContrato();
builder.Services.AddOpenApi();

var app = builder.Build();

app.UseErroresDelContrato();

// Contrato: sin redirección a https (no se llama UseHttpsRedirection).
app.UseTaihProteccion();
app.UseAuthentication();
app.UseAuthorization();

app.MapOpenApi();
app.MapScalarApiReference("/docs");
app.MapHealthChecks("/health").AllowAnonymous();
app.MapControllers().RequireAuthorization();

app.Run();

/// <summary>Punto de entrada visible para las pruebas de integración (WebApplicationFactory).</summary>
public partial class Program;
