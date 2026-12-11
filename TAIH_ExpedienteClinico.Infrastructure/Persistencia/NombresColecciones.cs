namespace TAIH_ExpedienteClinico.Infrastructure.Persistencia;

/// <summary>Colecciones de la base <c>hospital_expediente</c> (CLAUDE.md 4).</summary>
public static class NombresColecciones
{
    public const string Pacientes = "pacientes";
    public const string Mediciones = "mediciones";
    public const string Alergias = "alergias";
    public const string Diagnosticos = "diagnosticos";
    public const string Documentos = "documentos";
    public const string SolicitudesAddendum = "solicitudes_addendum";
    public const string AccesosEmergencia = "accesos_emergencia";
    public const string SolicitudesInstancia = "solicitudes_instancia";
    public const string Depuraciones = "depuraciones";
    public const string Respaldos = "respaldos";
    public const string CatalogoCie10 = "catalogo_cie10";
    public const string Contadores = "contadores";

    /// <summary>Bucket de GridFS para binarios de documentos y copias.</summary>
    public const string BucketArchivos = "archivos";
}
