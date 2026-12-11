namespace TAIH_ExpedienteClinico.Application.Comun;

/// <summary>Sección <c>Expediente</c> de la configuración.</summary>
public class ExpedienteOpciones
{
    public const string Seccion = "Expediente";

    /// <summary>Días sin actividad para proponer PASIVO (CU-22).</summary>
    public int DiasParaPasivo { get; set; } = 730;

    /// <summary>Años de conservación antes de depurar (CU-24, NOM-004).</summary>
    public int AniosConservacion { get; set; } = 5;
}

/// <summary>Sección <c>Emergencia</c> (CU-18).</summary>
public class EmergenciaOpciones
{
    public const string Seccion = "Emergencia";

    public int DuracionHoras { get; set; } = 2;
}

/// <summary>Sección <c>Archivos</c> (CU-12).</summary>
public class ArchivosOpciones
{
    public const string Seccion = "Archivos";

    public int TamanoMaximoMB { get; set; } = 10;
}

/// <summary>Sección <c>Contenido</c>: tamaño máximo del JSON libre de un documento.</summary>
public class ContenidoOpciones
{
    public const string Seccion = "Contenido";

    public int TamanoMaximoKB { get; set; } = 1024;
}
