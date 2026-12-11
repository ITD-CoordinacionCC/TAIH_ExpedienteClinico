using MongoDB.Bson;
using TAIH_ExpedienteClinico.Domain.Catalogos;
using TAIH_ExpedienteClinico.Domain.Reglas;

namespace TAIH_ExpedienteClinico.Domain.Entidades;

/// <summary>
/// Colección <c>pacientes</c> (CLAUDE.md 4.1): expediente + identidad, un documento por paciente.
/// Raíz de las relaciones 1:N por <see cref="PacienteUuid"/>.
/// </summary>
public class Paciente
{
    /// <summary>Nombre que se pone a un paciente no identificado (CLAUDE.md 15.5).</summary>
    public const string NombreNoIdentificado = "NO IDENTIFICADO";

    public ObjectId Id { get; set; }

    /// <summary>UUID v4 en minúsculas generado por EXP. Llave de integración entre módulos.</summary>
    public string PacienteUuid { get; set; } = string.Empty;

    /// <summary>Formato <c>EXP-AAAA-NNNNNN</c>.</summary>
    public string NumeroExpediente { get; set; } = string.Empty;

    public string Nombre { get; set; } = string.Empty;
    public string ApellidoPaterno { get; set; } = string.Empty;
    public string? ApellidoMaterno { get; set; }

    /// <summary>Nombre completo en mayúsculas y sin acentos; sirve para la búsqueda por prefijo (CU-03).</summary>
    public string NombreBusqueda { get; set; } = string.Empty;

    /// <summary>Null solo mientras la identidad es provisional (paciente no identificado, CLAUDE.md 15.5).</summary>
    public string? Curp { get; set; }

    /// <summary>ISO sin zona <c>YYYY-MM-DD</c>. Null solo con identidad provisional.</summary>
    public string? FechaNacimiento { get; set; }

    /// <summary><c>F</c> | <c>M</c>. Puede ser null con identidad provisional.</summary>
    public string? Sexo { get; set; }

    /// <summary>
    /// True si el expediente se abrió sin identificar al paciente (EXP-3 con <c>identificado=false</c>).
    /// Se completa con <c>PUT /api/pacientes/{uuid}/identidad</c>.
    /// </summary>
    public bool IdentidadProvisional { get; set; }

    /// <summary>Edad estimada al abrir un expediente provisional; se usa en EXP-4 si no hay fecha de nacimiento.</summary>
    public int? EdadAproximadaAnios { get; set; }

    /// <summary>Descripción física o de llegada de un paciente no identificado.</summary>
    public string? Descripcion { get; set; }
    public string? GrupoSanguineo { get; set; }
    public string? Rh { get; set; }

    /// <summary>Nunca se entrega a otros módulos.</summary>
    public Domicilio? Domicilio { get; set; }

    /// <summary>Solo Trabajo Social lo recibe (por EXP-2).</summary>
    public Contacto? Contacto { get; set; }

    public PersonaResponsable? PersonaResponsable { get; set; }

    public string EstadoExpediente { get; set; } = EstadosExpediente.Activo;

    /// <summary>False si lo abrió CE/URG sin que Registro validara (CU-01 flujo 2b).</summary>
    public bool DerechohabienciaValidada { get; set; }

    /// <summary>Copia de lo consultado a Trabajo Social; no se actualiza desde Expediente.</summary>
    public DerechohabienciaConsultada? Derechohabiencia { get; set; }

    public bool Fallecido { get; set; }

    /// <summary>ISO sin zona <c>YYYY-MM-DDTHH:mm:ss</c>.</summary>
    public string? FechaFallecimiento { get; set; }

    public OrigenRegistro Origen { get; set; } = new();

    public DateTime UltimaActividad { get; set; }

    public List<CambioPaciente> HistorialCambios { get; set; } = [];

    public DateTime CreadoEn { get; set; }
    public string CreadoPorPersonalUuid { get; set; } = string.Empty;
    public DateTime ActualizadoEn { get; set; }

    public string NombreCompleto =>
        string.Join(' ', new[] { Nombre, ApellidoPaterno, ApellidoMaterno }.Where(p => !string.IsNullOrWhiteSpace(p)));

    /// <summary>BLOQUEADO o EN_DEPURACION: consultable, no editable (CU-19 flujo 2a).</summary>
    public bool EsEditable =>
        EstadoExpediente is not (EstadosExpediente.Bloqueado or EstadosExpediente.EnDepuracion);

    /// <summary>Qué impide agregar documentos nuevos a este expediente (reglas 5 y 6).</summary>
    public RestriccionEscritura RestriccionParaDocumentos()
    {
        if (Fallecido)
        {
            return RestriccionEscritura.PacienteFallecido;
        }

        return EsEditable ? RestriccionEscritura.Ninguna : RestriccionEscritura.ExpedienteNoEditable;
    }

    /// <summary>Recalcula <see cref="NombreBusqueda"/> a partir del nombre actual.</summary>
    public void ActualizarNombreBusqueda() => NombreBusqueda = TextoNormalizado.ParaBusqueda(NombreCompleto);

    /// <summary>Edad cumplida en años a la fecha indicada; null si no se conoce la fecha de nacimiento.</summary>
    public int? EdadEn(DateOnly hoy)
    {
        if (string.IsNullOrEmpty(FechaNacimiento))
        {
            return null;
        }

        var nacimiento = DateOnly.ParseExact(FechaNacimiento, "yyyy-MM-dd");
        var edad = hoy.Year - nacimiento.Year;
        if (hoy < nacimiento.AddYears(edad))
        {
            edad--;
        }

        return edad;
    }
}

/// <summary>Resultado de verificar si un expediente acepta documentos nuevos.</summary>
public enum RestriccionEscritura
{
    Ninguna,
    PacienteFallecido,
    ExpedienteNoEditable
}

public class Domicilio
{
    public string? Calle { get; set; }
    public string? Numero { get; set; }
    public string? Colonia { get; set; }
    public string? Municipio { get; set; }
    public string? Estado { get; set; }
    public string? CodigoPostal { get; set; }
}

public class Contacto
{
    /// <summary>10 dígitos.</summary>
    public string? Telefono { get; set; }
    public string? Correo { get; set; }
}

public class PersonaResponsable
{
    public string? Nombre { get; set; }
    public string? Parentesco { get; set; }
    public string? Telefono { get; set; }
}

/// <summary>Copia de la derechohabiencia consultada a Trabajo Social (TS-A).</summary>
public class DerechohabienciaConsultada
{
    public string? NumeroAfiliacion { get; set; }
    public string? Tipo { get; set; }
    public bool Vigente { get; set; }
    public string? VigenteHasta { get; set; }
    public string? ClinicaAdscripcion { get; set; }
    public DateTime ConsultadoEn { get; set; }
}

/// <summary>Módulo y folio de quien abrió el expediente (idempotencia de EXP-3).</summary>
public class OrigenRegistro
{
    public string ModuloOrigen { get; set; } = string.Empty;
    public string FolioReferencia { get; set; } = string.Empty;
}

/// <summary>Un cambio en identificación o contacto (CU-04).</summary>
public class CambioPaciente
{
    public DateTime Fecha { get; set; }
    public string PersonalUuid { get; set; } = string.Empty;
    public string Campo { get; set; } = string.Empty;
    public string? ValorAnterior { get; set; }
    public string? ValorNuevo { get; set; }
}
