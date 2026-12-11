namespace TAIH_ExpedienteClinico.Application.Comun.Seguridad;

/// <summary>Permisos del módulo (CLAUDE.md 6.1, Anexo A).</summary>
public static class Permisos
{
    public const string PacienteBuscar = "EXP_PACIENTE_BUSCAR";
    public const string PacienteCrear = "EXP_PACIENTE_CREAR";
    public const string PacienteEditar = "EXP_PACIENTE_EDITAR";
    public const string FichaLeer = "EXP_FICHA_LEER";
    public const string HistoriaEscribir = "EXP_HISTORIA_ESCRIBIR";
    public const string NotaMedicaEscribir = "EXP_NOTA_MEDICA_ESCRIBIR";
    public const string NotaEnfermeriaEscribir = "EXP_NOTA_ENFERMERIA_ESCRIBIR";
    public const string ConsentimientoRegistrar = "EXP_CONSENTIMIENTO_REGISTRAR";
    public const string AdjuntoRegistrar = "EXP_ADJUNTO_REGISTRAR";
    public const string DocumentoLeer = "EXP_DOCUMENTO_LEER";
    public const string ResumenLeer = "EXP_RESUMEN_LEER";
    public const string HistorialLeer = "EXP_HISTORIAL_LEER";
    public const string Clasificar = "EXP_CLASIFICAR";
    public const string Respaldar = "EXP_RESPALDAR";
    public const string Depurar = "EXP_DEPURAR";
    public const string Firmar = "EXP_FIRMAR";
    public const string AddendumSolicitar = "EXP_ADDENDUM_SOLICITAR";
    public const string AddendumAutorizar = "EXP_ADDENDUM_AUTORIZAR";
    public const string EmergenciaSolicitar = "EXP_EMERGENCIA_SOLICITAR";
    public const string EmergenciaRevisar = "EXP_EMERGENCIA_REVISAR";
    public const string SolicitudAtender = "EXP_SOLICITUD_ATENDER";
    public const string Reportes = "EXP_REPORTES";
    public const string FallecimientoRegistrar = "EXP_FALLECIMIENTO_REGISTRAR";

    /// <summary>Permisos de lectura que concede un acceso de emergencia vigente sobre un paciente (CU-18).</summary>
    public static readonly IReadOnlyList<string> ConcedidosPorEmergencia =
        [FichaLeer, DocumentoLeer, ResumenLeer, HistorialLeer];
}

/// <summary>
/// Roles que trae el claim <c>rol</c> del token. Los de Expediente son definitivos (CLAUDE.md 14.2):
/// solo la forma <c>EXP_*</c>, sin equivalencias ni variantes.
/// </summary>
public static class Roles
{
    public const string Servicio = "SERVICIO";
    public const string Registro = "EXP_REGISTRO";
    public const string Medico = "EXP_MEDICO";
    public const string Enfermeria = "EXP_ENFERMERIA";
    public const string Responsable = "EXP_RESPONSABLE";
    public const string Admin = "EXP_ADMIN";

    public const string PrefijoExpediente = "EXP_";

    public static bool EsDeExpediente(string rol) => rol.StartsWith(PrefijoExpediente, StringComparison.Ordinal);
}
