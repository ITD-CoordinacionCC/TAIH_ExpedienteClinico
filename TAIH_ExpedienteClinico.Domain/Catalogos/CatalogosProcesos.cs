namespace TAIH_ExpedienteClinico.Domain.Catalogos;

/// <summary>Estados de una solicitud de addendum (CU-26).</summary>
public static class EstadosSolicitudAddendum
{
    public const string Pendiente = "PENDIENTE";
    public const string Autorizada = "AUTORIZADA";
    public const string Rechazada = "RECHAZADA";
    public const string Capturada = "CAPTURADA";

    public static readonly IReadOnlyList<string> Todos = [Pendiente, Autorizada, Rechazada, Capturada];
}

/// <summary>Estado de revisión de un acceso de emergencia (CU-18).</summary>
public static class EstadosRevisionEmergencia
{
    public const string Pendiente = "PENDIENTE";
    public const string Revisado = "REVISADO";

    public static readonly IReadOnlyList<string> Todos = [Pendiente, Revisado];
}

/// <summary>Estados de una solicitud de instancia (CU-28).</summary>
public static class EstadosSolicitudInstancia
{
    public const string Registrada = "REGISTRADA";
    public const string Aprobada = "APROBADA";
    public const string Rechazada = "RECHAZADA";
    public const string Entregada = "ENTREGADA";
    public const string Devuelta = "DEVUELTA";

    public static readonly IReadOnlyList<string> Todos = [Registrada, Aprobada, Rechazada, Entregada, Devuelta];
}

/// <summary>Decisión tomada al depurar un expediente (CU-24).</summary>
public static class DecisionesDepuracion
{
    public const string Baja = "BAJA";
    public const string ArchivoHistorico = "ARCHIVO_HISTORICO";

    public static readonly IReadOnlyList<string> Todos = [Baja, ArchivoHistorico];
}

/// <summary>Tipo de respaldo (CU-23).</summary>
public static class TiposRespaldo
{
    public const string Automatico = "AUTOMATICO";
    public const string Manual = "MANUAL";

    public static readonly IReadOnlyList<string> Todos = [Automatico, Manual];
}

/// <summary>Resultado de un respaldo (CU-23).</summary>
public static class EstadosRespaldo
{
    public const string Ok = "OK";
    public const string Fallido = "FALLIDO";

    public static readonly IReadOnlyList<string> Todos = [Ok, Fallido];
}

/// <summary>Resultado de la verificación de integridad tras restaurar (CU-23).</summary>
public static class ResultadosVerificacion
{
    public const string Ok = "OK";
    public const string Fallida = "FALLIDA";

    public static readonly IReadOnlyList<string> Todos = [Ok, Fallida];
}

/// <summary>
/// Códigos de módulo del hospital (CLAUDE.md 13.1 y 14.6: Piso Hospitalario es <c>HOS</c>, el código del contrato).
/// </summary>
public static class Modulos
{
    public const string Expediente = "EXP";
    public const string ConsultaExterna = "CE";
    public const string Urgencias = "URG";
    public const string PisoHospitalario = "HOS";
    public const string Quirofano = "QX";
    public const string Imagenologia = "IMG";
    public const string Farmacia = "FAR";
    public const string TrabajoSocial = "TS";
    public const string Almacen = "ALM";
    public const string Seguridad = "SEG";

    /// <summary>Origen usado cuando Registro abre el expediente desde la UI de Expediente.</summary>
    public const string Registro = "REGISTRO";

    /// <summary>Módulos que pueden abrir expediente por EXP-3 con token de servicio.</summary>
    public static readonly IReadOnlyList<string> QueAbrenExpediente = [ConsultaExterna, Urgencias];

    /// <summary>Módulos que pueden buscar pacientes y leer la ficha (EXP-1, EXP-2).</summary>
    public static readonly IReadOnlyList<string> QueConsultanPacientes =
        [ConsultaExterna, Urgencias, PisoHospitalario, Quirofano, Imagenologia, Farmacia, TrabajoSocial];

    /// <summary>Módulos que pueden leer el resumen clínico (EXP-4). Trabajo Social no.</summary>
    public static readonly IReadOnlyList<string> QueLeenResumen =
        [ConsultaExterna, Urgencias, PisoHospitalario, Quirofano, Imagenologia, Farmacia];

    /// <summary>Módulos que pueden registrar un fallecimiento por EXP-8 con token de servicio (13.6; hoy solo URG lo usa, 15.3).</summary>
    public static readonly IReadOnlyList<string> QueRegistranFallecimiento = [Urgencias, PisoHospitalario, Quirofano];

    /// <summary>Módulos que adjuntan documentos externos (EXP-6).</summary>
    public static readonly IReadOnlyList<string> QueAdjuntan = [Imagenologia, TrabajoSocial];

    /// <summary>Módulos que consultan documentos (EXP-7, EXP-9); la visibilidad fina la decide ReglasDocumentos.</summary>
    public static readonly IReadOnlyList<string> QueConsultanDocumentos = QueConsultanPacientes;
}
