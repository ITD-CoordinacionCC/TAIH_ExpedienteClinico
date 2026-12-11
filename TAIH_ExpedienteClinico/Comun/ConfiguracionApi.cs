using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using TAIH_ExpedienteClinico.Application.Comun.Resultados;
using TAIH_ExpedienteClinico.Infrastructure.Integraciones;

namespace TAIH_ExpedienteClinico.Api.Comun;

/// <summary>Configuración transversal de la API: secretos desde variables de entorno y errores en formato del contrato.</summary>
/// <remarks>
/// La autenticación vive en <see cref="AutenticacionSeguridad"/>. El límite de peticiones (429), las cabeceras de
/// seguridad y CORS los aporta la librería <c>TAIH.Seguridad.SecurityLibrary</c> (CLAUDE.md 14.4).
/// </remarks>
public static class ConfiguracionApi
{
    public const string VariableMongo = "MONGO_CONNECTION_STRING";

    /// <summary>
    /// Los secretos llegan por User Secrets (desarrollo) o por variables de entorno, nunca por el repositorio:
    /// <c>MONGO_CONNECTION_STRING</c> y <c>SEG_CLIENT_SECRET</c> (secreto de cliente de Seguridad, 14.3).
    /// </summary>
    public static void AplicarVariablesDeEntorno(ConfigurationManager configuracion)
    {
        Copiar(configuracion, VariableMongo, "Mongo:ConnectionString");
        Copiar(configuracion, SeguridadOpciones.VariableClientSecret, $"{SeguridadOpciones.Seccion}:ClientSecret");
    }

    private static void Copiar(ConfigurationManager configuracion, string variable, string clave)
    {
        var valor = Environment.GetEnvironmentVariable(variable);
        if (!string.IsNullOrWhiteSpace(valor))
        {
            configuracion[clave] = valor;
        }
    }

    /// <summary>JSON mal formado o tipos incorrectos en el cuerpo → 400 en formato del contrato.</summary>
    public static IMvcBuilder ConErroresDelContrato(this IMvcBuilder mvc) =>
        mvc.ConfigureApiBehaviorOptions(opciones => opciones.InvalidModelStateResponseFactory = contexto =>
        {
            var errores = contexto.ModelState
                .Where(e => e.Value?.Errors.Count > 0)
                .Select(e => Errores.DatoInvalido(
                    string.IsNullOrEmpty(e.Key) ? "cuerpo" : e.Key,
                    "El cuerpo no es JSON válido o un campo tiene un tipo incorrecto.",
                    "CUERPO_INVALIDO"))
                .ToList();
            return new BadRequestObjectResult(RespuestaError.De(errores));
        });

    /// <summary>Regla 12: un 500 nunca filtra detalles; se registra y se responde ERROR_INTERNO.</summary>
    public static void UseErroresDelContrato(this WebApplication app) =>
        app.UseExceptionHandler(rama => rama.Run(async contexto =>
        {
            var excepcion = contexto.Features.Get<IExceptionHandlerFeature>()?.Error;
            if (excepcion is BadHttpRequestException peticionInvalida)
            {
                var error = peticionInvalida.StatusCode == StatusCodes.Status413PayloadTooLarge
                    ? Errores.DatoInvalido("cuerpo", "El cuerpo excede el tamaño máximo permitido.", "CUERPO_DEMASIADO_GRANDE")
                    : Errores.DatoInvalido("cuerpo", peticionInvalida.Message, "CUERPO_INVALIDO");
                await EscritorErrores.EscribirAsync(contexto, error);
                return;
            }

            app.Logger.LogError(excepcion, "Error no controlado en {Ruta}.", contexto.Request.Path);
            await EscritorErrores.EscribirAsync(contexto,
                new Error("ERROR_INTERNO", "Error interno", "Ocurrió un error inesperado. Intente más tarde.", 500));
        }));
}
