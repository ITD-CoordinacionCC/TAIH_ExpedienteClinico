using MongoDB.Bson;

namespace TAIH_ExpedienteClinico.Domain.Entidades;

/// <summary>Colección <c>mediciones</c> (CLAUDE.md 4.2): peso, talla y signos vitales con fecha.</summary>
public class Medicion
{
    public ObjectId Id { get; set; }
    public string PacienteUuid { get; set; } = string.Empty;

    /// <summary><c>fechaHora</c> del documento de origen, ISO sin zona.</summary>
    public string FechaHora { get; set; } = string.Empty;

    public double? PesoKg { get; set; }
    public double? TallaCm { get; set; }

    /// <summary>Signos vitales tal como llegaron.</summary>
    public BsonDocument? SignosVitales { get; set; }

    public string FolioDocumento { get; set; } = string.Empty;
    public string ModuloOrigen { get; set; } = string.Empty;
    public DateTime CreadoEn { get; set; }
}

/// <summary>Colección <c>alergias</c> (CLAUDE.md 4.3). No se borra: se inactiva.</summary>
public class Alergia
{
    public ObjectId Id { get; set; }
    public string PacienteUuid { get; set; } = string.Empty;
    public string Sustancia { get; set; } = string.Empty;

    /// <summary>Minúsculas sin acentos; índice único con el paciente.</summary>
    public string SustanciaNormalizada { get; set; } = string.Empty;

    public string? Reaccion { get; set; }
    public string Gravedad { get; set; } = string.Empty;
    public bool Activa { get; set; } = true;
    public string RegistradaPorPersonalUuid { get; set; } = string.Empty;
    public string? FolioDocumentoOrigen { get; set; }
    public DateTime CreadoEn { get; set; }
    public DateTime ActualizadoEn { get; set; }
}

/// <summary>Colección <c>diagnosticos</c> (CLAUDE.md 4.4): vigentes y padecimientos crónicos.</summary>
public class Diagnostico
{
    public ObjectId Id { get; set; }
    public string PacienteUuid { get; set; } = string.Empty;

    /// <summary>Null si no existe en el catálogo; entonces <see cref="EnRevision"/> es true.</summary>
    public string? CodigoCie10 { get; set; }

    public string Descripcion { get; set; } = string.Empty;

    /// <summary>Descripción en mayúsculas y sin acentos: identifica los diagnósticos sin código CIE-10 (13.8).</summary>
    public string DescripcionNormalizada { get; set; } = string.Empty;

    public string? Tipo { get; set; }
    public string? Certeza { get; set; }
    public bool Cronico { get; set; }
    public bool Vigente { get; set; }
    public bool EnRevision { get; set; }

    /// <summary>ISO <c>YYYY-MM-DD</c>.</summary>
    public string Fecha { get; set; } = string.Empty;

    /// <summary>Nota de origen. Null en padecimientos crónicos capturados a mano.</summary>
    public string? FolioDocumento { get; set; }

    public DateTime CreadoEn { get; set; }
}

/// <summary>Colección <c>catalogo_cie10</c>. El <c>_id</c> es el propio código.</summary>
public class CatalogoCie10
{
    public string Id { get; set; } = string.Empty;
    public string Codigo { get; set; } = string.Empty;
    public string Descripcion { get; set; } = string.Empty;
    public bool Activo { get; set; } = true;
}

/// <summary>Colección <c>contadores</c>: <c>_id</c> = <c>&lt;serie&gt;-&lt;año&gt;</c>.</summary>
public class Contador
{
    public string Id { get; set; } = string.Empty;
    public int Valor { get; set; }
}
