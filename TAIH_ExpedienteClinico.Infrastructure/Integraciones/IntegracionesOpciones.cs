namespace TAIH_ExpedienteClinico.Infrastructure.Integraciones;

/// <summary>Sección <c>Integraciones</c>: una entrada por cada módulo que consumimos (regla 6 del contrato).</summary>
public class IntegracionesOpciones
{
    public const string Seccion = "Integraciones";
    public const string ModoSimulado = "Simulado";
    public const string ModoHttp = "Http";
    public const string ModoSeguridad = "Seguridad";

    /// <summary>Timeout de las llamadas salientes (contrato: 5 segundos).</summary>
    public int TimeoutSegundos { get; set; } = 5;

    public IntegracionOpciones Derechohabiencia { get; set; } = new();

    public IntegracionOpciones Personal { get; set; } = new();

    /// <summary>
    /// Cómo obtiene Expediente su token de servicio para llamar a otros módulos (CLAUDE.md 14.3):
    /// <c>Simulado</c> (texto fijo; hoy Seguridad aún no emite tokens de servicio) o <c>Seguridad</c> (client_credentials).
    /// </summary>
    public IntegracionOpciones TokenServicio { get; set; } = new();
}

public class IntegracionOpciones
{
    /// <summary><c>Simulado</c> mientras el otro módulo no tenga API; <c>Http</c> (o <c>Seguridad</c>) cuando la tenga.</summary>
    public string Modo { get; set; } = IntegracionesOpciones.ModoSimulado;

    public string BaseUrl { get; set; } = string.Empty;

    public bool EsHttp => string.Equals(Modo, IntegracionesOpciones.ModoHttp, StringComparison.OrdinalIgnoreCase);

    public bool EsSeguridad => string.Equals(Modo, IntegracionesOpciones.ModoSeguridad, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Sección <c>Seguridad</c> (CLAUDE.md 14): dirección del módulo de Seguridad (emisor único de los JWT) y credenciales
/// de cliente de Expediente. <see cref="ClientSecret"/> llega solo por la variable de entorno <c>SEG_CLIENT_SECRET</c>.
/// </summary>
public class SeguridadOpciones
{
    public const string Seccion = "Seguridad";
    public const string VariableClientSecret = "SEG_CLIENT_SECRET";

    /// <summary>En desarrollo <c>http://localhost:5089</c>. Su JWKS valida los tokens.</summary>
    public string Url { get; set; } = string.Empty;

    /// <summary>False solo si la URL de Seguridad es http (ambiente de pruebas).</summary>
    public bool RequireHttpsMetadata { get; set; }

    /// <summary>
    /// Plan B de 14.1: descargar directamente <c>{Url}/.well-known/jwks.json</c> si la metadata de Discovery falla.
    /// </summary>
    public bool JwksDirecto { get; set; }

    public string ClientId { get; set; } = "expediente";

    public string ClientSecret { get; set; } = string.Empty;
}
