using System.Text.Json;

namespace TAIH_ExpedienteClinico.Web;

/// <summary>Contenido de <c>/config.js</c>: lo que el navegador necesita saber. Nunca lleva secretos.</summary>
public static class ConfiguracionNavegador
{
    public static string Crear(IConfiguration configuracion, bool sso) =>
        "window.EXP_CONFIG = " + JsonSerializer.Serialize(new
        {
            // URL de la API para el navegador sin SSO. Vacía = mismo host que la página, puerto 5104.
            apiBaseUrl = configuracion["ApiBaseUrl"] ?? string.Empty,
            puertoApi = configuracion.GetValue("PuertoApi", 5104),
            sso
        }) + ";";
}
