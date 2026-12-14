namespace TAIH_ExpedienteClinico.Application.Comun.Abstracciones;

/// <summary>Resultado de consultar la derechohabiencia a Trabajo Social (TS-A).</summary>
public enum EstadoDerechohabiencia
{
    Vigente,
    Vencida,
    Inexistente,
    NoDisponible
}

public sealed record DatosDerechohabiencia(
    string NumeroAfiliacion,
    string Curp,
    string Tipo,
    bool Vigente,
    string? VigenteHasta,
    string? ClinicaAdscripcion);

public sealed record ConsultaDerechohabiencia(EstadoDerechohabiencia Estado, DatosDerechohabiencia? Datos);

/// <summary>TS-A. Implementaciones: Simulado y Http (<c>Integraciones:Derechohabiencia:Modo</c>).</summary>
public interface IDerechohabienciaClient
{
    Task<ConsultaDerechohabiencia> ConsultarAsync(string? curp, string? numeroAfiliacion, CancellationToken ct);
}

/// <summary>TS-B tal como lo aceptó Trabajo Social (CLAUDE.md 13.3): usa <c>puesto</c>, no <c>tipoPersonal</c>.</summary>
public sealed record DatosPersonal(
    string PersonalUuid,
    string NombreCompleto,
    string? Puesto,
    string? Especialidad,
    string? CedulaProfesional,
    string? Turno,
    bool? Activo);

/// <summary>TS-B. Implementaciones: Simulado y Http (<c>Integraciones:Personal:Modo</c>).</summary>
public interface IPersonalClient
{
    /// <summary>Null si no existe o no se pudo consultar (se muestra solo el UUID).</summary>
    Task<DatosPersonal?> ObtenerAsync(string personalUuid, CancellationToken ct);
}
