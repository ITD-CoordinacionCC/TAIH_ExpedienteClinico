namespace TAIH_ExpedienteClinico.Web;

/// <summary>Configuración del inicio de sesión con Seguridad (sección <c>Seguridad</c>).</summary>
public sealed class SsoOpciones
{
    public const string Seccion = "Seguridad";

    /// <summary>Dirección de Seguridad vista desde este servidor.</summary>
    public string Url { get; set; } = "";

    /// <summary>Dirección de Seguridad vista desde el navegador; vacía = la misma que <see cref="Url"/>.</summary>
    public string UrlNavegador { get; set; } = "";

    public string ClientId { get; set; } = "expediente";

    /// <summary>Solo por la variable de entorno <c>SEG_CLIENT_SECRET</c>; nunca en el repositorio.</summary>
    public string ClientSecret { get; set; } = "";

    public bool RequireHttpsMetadata { get; set; } = true;

    public bool Activo => !string.IsNullOrWhiteSpace(Url) && !string.IsNullOrWhiteSpace(ClientSecret);
}
