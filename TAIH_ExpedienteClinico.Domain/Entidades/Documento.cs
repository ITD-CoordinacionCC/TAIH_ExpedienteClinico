using MongoDB.Bson;
using TAIH_ExpedienteClinico.Domain.Catalogos;

namespace TAIH_ExpedienteClinico.Domain.Entidades;

/// <summary>
/// Colección <c>documentos</c> (CLAUDE.md 4.5): clínicos (EXP-5, EXP-8) y adjuntos (EXP-6).
/// Un documento FIRMADO o REGISTRADO no se modifica ni se borra: solo se agregan addenda.
/// </summary>
public class Documento
{
    public ObjectId Id { get; set; }

    /// <summary><c>EXP-AAAA-NNNNNN</c>, contador anual propio de documentos.</summary>
    public string FolioDocumento { get; set; } = string.Empty;

    public string PacienteUuid { get; set; } = string.Empty;
    public string Categoria { get; set; } = string.Empty;
    public string TipoDocumento { get; set; } = string.Empty;

    /// <summary>Solo con NOTA_MEDICA.</summary>
    public string? TipoNota { get; set; }

    public string ModuloOrigen { get; set; } = string.Empty;
    public string FolioReferencia { get; set; } = string.Empty;
    public string AutorPersonalUuid { get; set; } = string.Empty;

    /// <summary>Clínicos: fecha y hora ISO sin zona.</summary>
    public string? FechaHora { get; set; }

    /// <summary>Adjuntos: fecha ISO <c>YYYY-MM-DD</c>.</summary>
    public string? FechaDocumento { get; set; }

    public string? Titulo { get; set; }
    public string? FolioOrden { get; set; }
    /// <summary>
    /// EXP-6 Imagenología: referencia a las imágenes (siguen en el PACS). Texto u objeto, se guarda tal como llega (13.4).
    /// </summary>
    public BsonValue? ReferenciaImagenes { get; set; }

    /// <summary>Contenido libre; se guarda completo y sin modificar.</summary>
    public BsonDocument Contenido { get; set; } = [];

    public ArchivoDocumento? Archivo { get; set; }

    public string Estado { get; set; } = string.Empty;
    public DateTime? FirmadoEn { get; set; }
    public string? FirmadoPorPersonalUuid { get; set; }

    public List<Addendum> Addenda { get; set; } = [];

    public DateTime CreadoEn { get; set; }

    public bool EsBorrador => Estado == EstadosDocumento.Borrador;

    /// <summary>Fecha con la que se ordena: <see cref="FechaHora"/> o, en adjuntos, <see cref="FechaDocumento"/>.</summary>
    public string FechaOrden => FechaHora ?? FechaDocumento ?? string.Empty;

    /// <summary>Firma un borrador (CU-25). Después de esto el documento es inalterable.</summary>
    public void Firmar(string personalUuid, DateTime ahoraUtc)
    {
        if (!EsBorrador)
        {
            throw new InvalidOperationException($"El documento {FolioDocumento} no está en BORRADOR.");
        }

        Estado = EstadosDocumento.Firmado;
        FirmadoEn = ahoraUtc;
        FirmadoPorPersonalUuid = personalUuid;
    }
}

/// <summary>Metadatos de un archivo adjunto; el binario vive en GridFS (bucket <c>archivos</c>).</summary>
public class ArchivoDocumento
{
    public string Nombre { get; set; } = string.Empty;
    public string TipoMime { get; set; } = string.Empty;
    public long TamanoBytes { get; set; }
    public string Sha256 { get; set; } = string.Empty;
    public ObjectId GridFsId { get; set; }
}

/// <summary>Corrección embebida en <see cref="Documento.Addenda"/> (CU-26). Nunca se edita ni se borra.</summary>
public class Addendum
{
    public Guid AddendumId { get; set; }
    public string Texto { get; set; } = string.Empty;
    public string AutorPersonalUuid { get; set; } = string.Empty;
    public string AutorizadoPorPersonalUuid { get; set; } = string.Empty;
    public ObjectId SolicitudId { get; set; }
    public DateTime FechaHora { get; set; }
    public string Motivo { get; set; } = string.Empty;
}
