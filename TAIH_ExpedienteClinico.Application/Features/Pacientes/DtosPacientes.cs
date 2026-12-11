using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;
using TAIH_ExpedienteClinico.Domain.Entidades;

namespace TAIH_ExpedienteClinico.Application.Features.Pacientes;

/// <summary>Renglón de EXP-1.</summary>
public sealed record PacienteEncontradoDto(
    string PacienteUuid,
    string NumeroExpediente,
    string NombreCompleto,
    string? Curp,
    string? FechaNacimiento,
    string? Sexo);

/// <summary>Respuesta de EXP-3. <c>identidadProvisional</c> es true si se abrió sin identificar al paciente (15.5).</summary>
public sealed record ExpedienteAbiertoDto(
    string PacienteUuid,
    string NumeroExpediente,
    string EstadoExpediente,
    bool DerechohabienciaValidada,
    bool IdentidadProvisional);

/// <summary>EXP-2 tal como lo define el contrato. <see cref="Contacto"/> es null salvo para Trabajo Social.</summary>
public record FichaPacienteDto
{
    public required string PacienteUuid { get; init; }
    public required string NumeroExpediente { get; init; }
    public required string Nombre { get; init; }
    public required string ApellidoPaterno { get; init; }
    public string? ApellidoMaterno { get; init; }
    public string? Curp { get; init; }
    public string? FechaNacimiento { get; init; }
    public string? Sexo { get; init; }
    public required string EstadoExpediente { get; init; }
    public bool Fallecido { get; init; }
    public string? FechaFallecimiento { get; init; }
    public object? Contacto { get; init; }
}

/// <summary>Contacto que recibe Trabajo Social por EXP-2.</summary>
public sealed record ContactoTrabajoSocialDto(string? Telefono, PersonaResponsableTrabajoSocialDto? PersonaResponsable);

public sealed record PersonaResponsableTrabajoSocialDto(string? Nombre, string? Telefono);

/// <summary>Ficha para usuarios de Expediente (Anexo C): agrega identidad completa, derechohabiencia y contacto.</summary>
public sealed record FichaPacienteDetalladaDto : FichaPacienteDto
{
    /// <summary>15.5: expediente abierto sin identificar al paciente; se completa con PUT /identidad.</summary>
    public bool IdentidadProvisional { get; init; }
    public int? EdadAproximadaAnios { get; init; }
    public string? Descripcion { get; init; }

    public string? GrupoSanguineo { get; init; }
    public string? Rh { get; init; }
    public bool DerechohabienciaValidada { get; init; }
    public DerechohabienciaDto? Derechohabiencia { get; init; }
    public PersonaResponsable? PersonaResponsable { get; init; }

    /// <summary>Solo para usuarios con EXP_PACIENTE_EDITAR; nunca para otros módulos.</summary>
    public Domicilio? Domicilio { get; init; }

    /// <summary>Solo para usuarios con EXP_PACIENTE_EDITAR (CU-04).</summary>
    public IReadOnlyList<CambioPacienteDto>? HistorialCambios { get; init; }

    public required string UltimaActividad { get; init; }
}

public sealed record DerechohabienciaDto(
    string? NumeroAfiliacion,
    string? Tipo,
    bool Vigente,
    string? VigenteHasta,
    string? ClinicaAdscripcion,
    string ConsultadoEn);

public sealed record CambioPacienteDto(string Fecha, string PersonalUuid, string Campo, string? ValorAnterior, string? ValorNuevo);

/// <summary>Arma las distintas vistas de un paciente.</summary>
public static class MapeoPaciente
{
    public static PacienteEncontradoDto AEncontrado(Paciente p) =>
        new(p.PacienteUuid, p.NumeroExpediente, p.NombreCompleto, p.Curp, p.FechaNacimiento, p.Sexo);

    public static ExpedienteAbiertoDto AAbierto(Paciente p) =>
        new(p.PacienteUuid, p.NumeroExpediente, p.EstadoExpediente, p.DerechohabienciaValidada, p.IdentidadProvisional);

    public static FichaPacienteDto AFichaServicio(Paciente p, bool incluirContacto) => new()
    {
        PacienteUuid = p.PacienteUuid,
        NumeroExpediente = p.NumeroExpediente,
        Nombre = p.Nombre,
        ApellidoPaterno = p.ApellidoPaterno,
        ApellidoMaterno = p.ApellidoMaterno,
        Curp = p.Curp,
        FechaNacimiento = p.FechaNacimiento,
        Sexo = p.Sexo,
        EstadoExpediente = p.EstadoExpediente,
        Fallecido = p.Fallecido,
        FechaFallecimiento = p.FechaFallecimiento,
        Contacto = incluirContacto
            ? new ContactoTrabajoSocialDto(
                p.Contacto?.Telefono,
                p.PersonaResponsable is null
                    ? null
                    : new PersonaResponsableTrabajoSocialDto(p.PersonaResponsable.Nombre, p.PersonaResponsable.Telefono))
            : null
    };

    public static FichaPacienteDetalladaDto AFichaUsuario(Paciente p, bool incluirDatosAdministrativos, IReloj reloj) => new()
    {
        PacienteUuid = p.PacienteUuid,
        NumeroExpediente = p.NumeroExpediente,
        Nombre = p.Nombre,
        ApellidoPaterno = p.ApellidoPaterno,
        ApellidoMaterno = p.ApellidoMaterno,
        Curp = p.Curp,
        FechaNacimiento = p.FechaNacimiento,
        Sexo = p.Sexo,
        EstadoExpediente = p.EstadoExpediente,
        Fallecido = p.Fallecido,
        FechaFallecimiento = p.FechaFallecimiento,
        Contacto = p.Contacto,
        IdentidadProvisional = p.IdentidadProvisional,
        EdadAproximadaAnios = p.EdadAproximadaAnios,
        Descripcion = p.Descripcion,
        GrupoSanguineo = p.GrupoSanguineo,
        Rh = p.Rh,
        DerechohabienciaValidada = p.DerechohabienciaValidada,
        Derechohabiencia = p.Derechohabiencia is { } d
            ? new DerechohabienciaDto(d.NumeroAfiliacion, d.Tipo, d.Vigente, d.VigenteHasta, d.ClinicaAdscripcion, reloj.ALocal(d.ConsultadoEn))
            : null,
        PersonaResponsable = p.PersonaResponsable,
        Domicilio = incluirDatosAdministrativos ? p.Domicilio : null,
        HistorialCambios = incluirDatosAdministrativos
            ? p.HistorialCambios
                .OrderByDescending(c => c.Fecha)
                .Select(c => new CambioPacienteDto(reloj.ALocal(c.Fecha), c.PersonalUuid, c.Campo, c.ValorAnterior, c.ValorNuevo))
                .ToList()
            : null,
        UltimaActividad = reloj.ALocal(p.UltimaActividad)
    };
}
