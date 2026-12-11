using MongoDB.Bson;
using TAIH_ExpedienteClinico.Domain.Catalogos;

namespace TAIH_ExpedienteClinico.Domain.Entidades;

/// <summary>Colección <c>solicitudes_addendum</c> (CU-26): solicita el autor, autoriza el Responsable, captura el autor.</summary>
public class SolicitudAddendum
{
    public ObjectId Id { get; set; }
    public string FolioDocumento { get; set; } = string.Empty;
    public string PacienteUuid { get; set; } = string.Empty;
    public string SolicitadaPorPersonalUuid { get; set; } = string.Empty;
    public string Motivo { get; set; } = string.Empty;
    public string Estado { get; set; } = EstadosSolicitudAddendum.Pendiente;
    public string? ResueltaPorPersonalUuid { get; set; }
    public string? MotivoRechazo { get; set; }
    public DateTime CreadoEn { get; set; }
    public DateTime? ResueltaEn { get; set; }
}

/// <summary>Colección <c>accesos_emergencia</c> (CU-18): acceso temporal y excepcional.</summary>
public class AccesoEmergencia
{
    public ObjectId Id { get; set; }
    public string PacienteUuid { get; set; } = string.Empty;
    public IdentidadSolicitante SolicitanteIdentidad { get; set; } = new();
    public string Motivo { get; set; } = string.Empty;
    public DateTime Inicio { get; set; }
    public DateTime ExpiraEn { get; set; }
    public bool Excepcional { get; set; } = true;
    public string EstadoRevision { get; set; } = EstadosRevisionEmergencia.Pendiente;
    public string? RevisadoPorPersonalUuid { get; set; }
    public DateTime? RevisadoEn { get; set; }
    public string? ComentarioRevision { get; set; }

    public bool EstaVigente(DateTime ahoraUtc) => ahoraUtc < ExpiraEn;
}

public class IdentidadSolicitante
{
    public string PersonalUuid { get; set; } = string.Empty;
    public string Rol { get; set; } = string.Empty;
}

/// <summary>Colección <c>solicitudes_instancia</c> (CU-28, incluye la copia del antiguo CU-29).</summary>
public class SolicitudInstancia
{
    public ObjectId Id { get; set; }

    /// <summary><c>EXP-SOL-AAAA-NNNNNN</c>.</summary>
    public string FolioSolicitud { get; set; } = string.Empty;

    public string PacienteUuid { get; set; } = string.Empty;
    public SolicitanteInstancia Solicitante { get; set; } = new();
    public string Fundamento { get; set; } = string.Empty;

    /// <summary>ISO <c>YYYY-MM-DD</c>.</summary>
    public string FechaSolicitud { get; set; } = string.Empty;

    public string Estado { get; set; } = EstadosSolicitudInstancia.Registrada;
    public string? ResueltaPorPersonalUuid { get; set; }
    public string? MotivoResolucion { get; set; }
    public List<string> DocumentosIncluidos { get; set; } = [];
    public EntregaCopia? Entrega { get; set; }
    public DateTime CreadoEn { get; set; }
}

public class SolicitanteInstancia
{
    public string Nombre { get; set; } = string.Empty;
    public string Institucion { get; set; } = string.Empty;
}

public class EntregaCopia
{
    public DateTime Fecha { get; set; }
    public string FolioCopia { get; set; } = string.Empty;
    public ObjectId ArchivoGridFsId { get; set; }
    public string EntregadoPorPersonalUuid { get; set; } = string.Empty;
}

/// <summary>Colección <c>depuraciones</c> (CU-24): acta de baja o traslado a archivo histórico.</summary>
public class Depuracion
{
    public ObjectId Id { get; set; }
    public string FolioActa { get; set; } = string.Empty;
    public string PacienteUuid { get; set; } = string.Empty;

    /// <summary>ISO <c>YYYY-MM-DD</c>.</summary>
    public string UltimoActoMedico { get; set; } = string.Empty;

    public int PlazoAnios { get; set; } = 5;
    public string Decision { get; set; } = string.Empty;
    public string AutorizadaPorPersonalUuid { get; set; } = string.Empty;
    public DateTime Fecha { get; set; }
    public bool ProcesoLegalAbierto { get; set; }
}

/// <summary>Colección <c>respaldos</c> (CU-23).</summary>
public class Respaldo
{
    public ObjectId Id { get; set; }
    public DateTime Fecha { get; set; }
    public string Tipo { get; set; } = string.Empty;
    public string Ruta { get; set; } = string.Empty;
    public long TamanoBytes { get; set; }
    public string Sha256 { get; set; } = string.Empty;
    public string Estado { get; set; } = string.Empty;
    public string? DetalleError { get; set; }
    public DateTime? RestauradoEn { get; set; }
    public string? VerificacionIntegridad { get; set; }
}
