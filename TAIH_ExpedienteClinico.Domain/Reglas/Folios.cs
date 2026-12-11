namespace TAIH_ExpedienteClinico.Domain.Reglas;

/// <summary>Series de folios (colección <c>contadores</c>) y su formato de salida.</summary>
public static class Folios
{
    public const string SerieExpediente = "expediente";
    public const string SerieDocumento = "documento";
    public const string SerieSolicitud = "solicitud";
    public const string SerieDepuracion = "depuracion";
    public const string SerieCopia = "copia";

    /// <summary>Prefijo de cada serie. Todos empiezan con el código del módulo (EXP).</summary>
    public static string Prefijo(string serie) => serie switch
    {
        SerieExpediente => "EXP",
        SerieDocumento => "EXP",
        SerieSolicitud => "EXP-SOL",
        SerieDepuracion => "EXP-DEP",
        SerieCopia => "EXP-COP",
        _ => throw new ArgumentOutOfRangeException(nameof(serie), serie, "Serie de folio desconocida.")
    };

    /// <summary>Llave del contador: <c>&lt;serie&gt;-&lt;año&gt;</c>.</summary>
    public static string LlaveContador(string serie, int anio) => $"{serie}-{anio}";

    /// <summary>Formato <c>&lt;prefijo&gt;-AAAA-NNNNNN</c>, p. ej. <c>EXP-2026-000045</c>.</summary>
    public static string Formatear(string serie, int anio, int valor) => $"{Prefijo(serie)}-{anio}-{valor:D6}";
}
