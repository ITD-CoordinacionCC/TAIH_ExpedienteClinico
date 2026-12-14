namespace TAIH_ExpedienteClinico.Domain.Catalogos;

/// <summary>Categoría de un documento: clínico (EXP-5, EXP-8) o adjunto (EXP-6).</summary>
public static class CategoriasDocumento
{
    public const string Clinico = "CLINICO";
    public const string Adjunto = "ADJUNTO";

    public static readonly IReadOnlyList<string> Todos = [Clinico, Adjunto];
}

/// <summary>Tipos de documento clínicos y adjuntos.</summary>
public static class TiposDocumento
{
    // Clínicos (EXP-5)
    public const string HistoriaClinica = "HISTORIA_CLINICA";
    public const string NotaMedica = "NOTA_MEDICA";
    public const string NotaEnfermeria = "NOTA_ENFERMERIA";
    public const string Consentimiento = "CONSENTIMIENTO";
    public const string NotaAnestesica = "NOTA_ANESTESICA";
    public const string NotaPostoperatoria = "NOTA_POSTOPERATORIA";
    public const string IncidenciaQuirurgica = "INCIDENCIA_QUIRURGICA";

    /// <summary>Resumen de estancia de Piso Hospitalario (CLAUDE.md 13.7).</summary>
    public const string ResumenEstancia = "RESUMEN_ESTANCIA";

    /// <summary>Reporte de atención que Urgencias manda al cerrar el folio (CLAUDE.md 15.2).</summary>
    public const string ReporteAtencionUrgencias = "REPORTE_ATENCION_URGENCIAS";

    // Clínico interno: solo lo crea EXP-8.
    public const string Fallecimiento = "FALLECIMIENTO";

    // Adjuntos (EXP-6)
    public const string ResultadoImagenologia = "RESULTADO_IMAGENOLOGIA";
    public const string ResultadoLaboratorio = "RESULTADO_LABORATORIO";
    public const string NotaTrabajoSocial = "NOTA_TRABAJO_SOCIAL";
    public const string Otro = "OTRO";

    /// <summary>Tipos que se aceptan por EXP-5 (no incluye FALLECIMIENTO).</summary>
    public static readonly IReadOnlyList<string> ClinicosRecibibles =
    [
        HistoriaClinica, NotaMedica, NotaEnfermeria, Consentimiento,
        NotaAnestesica, NotaPostoperatoria, IncidenciaQuirurgica, ResumenEstancia, ReporteAtencionUrgencias
    ];

    /// <summary>Tipos que se aceptan por EXP-6.</summary>
    public static readonly IReadOnlyList<string> Adjuntos =
    [
        ResultadoImagenologia, ResultadoLaboratorio, NotaTrabajoSocial, Otro
    ];
}

/// <summary>Subtipo de nota; solo aplica con <see cref="TiposDocumento.NotaMedica"/>.</summary>
public static class TiposNota
{
    public const string Consulta = "CONSULTA";
    public const string Evolucion = "EVOLUCION";
    public const string Interconsulta = "INTERCONSULTA";
    public const string Referencia = "REFERENCIA";

    public static readonly IReadOnlyList<string> Todos = [Consulta, Evolucion, Interconsulta, Referencia];
}

/// <summary>Estado de un documento. FIRMADO y REGISTRADO son inmutables.</summary>
public static class EstadosDocumento
{
    public const string Borrador = "BORRADOR";
    public const string Firmado = "FIRMADO";
    public const string Registrado = "REGISTRADO";

    public static readonly IReadOnlyList<string> Todos = [Borrador, Firmado, Registrado];
}

/// <summary>Tipos MIME permitidos para <c>archivo</c> (CU-12).</summary>
public static class TiposMimePermitidos
{
    public const string Pdf = "application/pdf";
    public const string Png = "image/png";
    public const string Jpeg = "image/jpeg";

    public static readonly IReadOnlyList<string> Todos = [Pdf, Png, Jpeg];
}
