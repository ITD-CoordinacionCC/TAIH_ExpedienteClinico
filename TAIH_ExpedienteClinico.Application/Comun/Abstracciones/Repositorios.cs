using MongoDB.Bson;
using TAIH_ExpedienteClinico.Domain.Entidades;

namespace TAIH_ExpedienteClinico.Application.Comun.Abstracciones;

// CQRS: las interfaces *Repositorio escriben y leen en el PRIMARIO (las usan los Commands);
// las interfaces *Lectura leen de la RÉPLICA secundaria (las usan los Queries).
// Los Insertar* lanzan RegistroDuplicadoException si violan un índice único.

public sealed record FiltroPacientes(
    string? Curp,
    string? NumeroExpediente,
    string? NumeroAfiliacion,
    IReadOnlyList<string> PalabrasNombre);

public interface IPacientesRepositorio
{
    Task<Paciente?> ObtenerPorUuidAsync(string pacienteUuid, CancellationToken ct);

    Task<Paciente?> ObtenerPorOrigenAsync(string moduloOrigen, string folioReferencia, CancellationToken ct);

    Task<Paciente?> ObtenerPorCurpAsync(string curp, CancellationToken ct);

    Task InsertarAsync(Paciente paciente, CancellationToken ct);

    Task ReemplazarAsync(Paciente paciente, CancellationToken ct);

    /// <summary>Actualiza ultimaActividad y regresa PASIVO a ACTIVO (CU-22 flujo 3a), sin tocar el resto.</summary>
    Task RegistrarActividadAsync(string pacienteUuid, DateTime ahoraUtc, CancellationToken ct);

    /// <summary>Marca al paciente como fallecido (CU-40). El estado del expediente no cambia.</summary>
    Task MarcarFallecidoAsync(string pacienteUuid, string fechaFallecimiento, DateTime ahoraUtc, CancellationToken ct);

    /// <summary>Pasa a PASIVO los ACTIVO de la lista que siguen sin actividad desde <paramref name="limiteUtc"/>.</summary>
    Task<long> MarcarPasivosAsync(IReadOnlyCollection<string> pacientesUuid, DateTime limiteUtc, DateTime ahoraUtc, CancellationToken ct);
}

public interface IPacientesLectura
{
    Task<Paciente?> ObtenerPorUuidAsync(string pacienteUuid, CancellationToken ct);

    Task<IReadOnlyList<Paciente>> BuscarAsync(FiltroPacientes filtro, int limite, CancellationToken ct);

    /// <summary>Pacientes en alguno de <paramref name="estados"/> cuya última actividad es anterior a <paramref name="limiteUtc"/>.</summary>
    Task<IReadOnlyList<Paciente>> ListarSinActividadAsync(DateTime limiteUtc, IReadOnlyCollection<string> estados, int limite, CancellationToken ct);
}

public interface IDocumentosRepositorio
{
    Task<Documento?> ObtenerPorFolioAsync(string folioDocumento, CancellationToken ct);

    Task<Documento?> ObtenerPorOrigenAsync(string moduloOrigen, string folioReferencia, CancellationToken ct);

    Task InsertarAsync(Documento documento, CancellationToken ct);

    Task ReemplazarAsync(Documento documento, CancellationToken ct);

    /// <summary>Agrega un addendum sin tocar el resto del documento.</summary>
    Task AgregarAddendumAsync(string folioDocumento, Addendum addendum, CancellationToken ct);
}

public interface IDocumentosLectura
{
    Task<Documento?> ObtenerPorFolioAsync(string folioDocumento, CancellationToken ct);

    /// <summary>Documentos del paciente, del más reciente al más antiguo.</summary>
    Task<IReadOnlyList<Documento>> ListarPorPacienteAsync(
        string pacienteUuid, string? tipoDocumento, string? desde, string? categoria, CancellationToken ct);

    /// <summary>Documento clínico (no borrador) más reciente.</summary>
    Task<Documento?> UltimoClinicoAsync(string pacienteUuid, CancellationToken ct);
}

public interface IMedicionesRepositorio
{
    Task InsertarAsync(Medicion medicion, CancellationToken ct);
}

public interface IMedicionesLectura
{
    Task<Medicion?> UltimaConPesoAsync(string pacienteUuid, CancellationToken ct);

    Task<Medicion?> UltimaConTallaAsync(string pacienteUuid, CancellationToken ct);
}

public interface IAlergiasRepositorio
{
    Task<Alergia?> ObtenerPorIdAsync(ObjectId id, CancellationToken ct);

    Task<Alergia?> ObtenerPorSustanciaAsync(string pacienteUuid, string sustanciaNormalizada, CancellationToken ct);

    Task InsertarAsync(Alergia alergia, CancellationToken ct);

    Task ReemplazarAsync(Alergia alergia, CancellationToken ct);
}

public interface IAlergiasLectura
{
    Task<IReadOnlyList<Alergia>> ListarAsync(string pacienteUuid, bool soloActivas, CancellationToken ct);
}

public interface IDiagnosticosRepositorio
{
    /// <summary>Diagnóstico del paciente con ese código CIE-10, vigente o no (13.8: un registro por código).</summary>
    Task<Diagnostico?> ObtenerPorCodigoAsync(string pacienteUuid, string codigoCie10, CancellationToken ct);

    /// <summary>Diagnóstico sin código identificado por su descripción normalizada (13.8).</summary>
    Task<Diagnostico?> ObtenerSinCodigoAsync(string pacienteUuid, string descripcionNormalizada, CancellationToken ct);

    Task<Diagnostico?> ObtenerPorIdAsync(string pacienteUuid, string diagnosticoId, CancellationToken ct);

    Task InsertarAsync(Diagnostico diagnostico, CancellationToken ct);

    Task ReemplazarAsync(Diagnostico diagnostico, CancellationToken ct);
}

public interface IDiagnosticosLectura
{
    Task<IReadOnlyList<Diagnostico>> ListarAsync(string pacienteUuid, CancellationToken ct);

    Task<IReadOnlyList<Diagnostico>> ListarCronicosAsync(string pacienteUuid, CancellationToken ct);

    Task<IReadOnlyList<Diagnostico>> ListarVigentesAsync(string pacienteUuid, CancellationToken ct);
}

public interface ICatalogoCie10Lectura
{
    Task<CatalogoCie10?> ObtenerAsync(string codigo, CancellationToken ct);

    Task<IReadOnlyList<CatalogoCie10>> BuscarAsync(string texto, int limite, CancellationToken ct);
}

public interface ISolicitudesAddendumRepositorio
{
    Task<SolicitudAddendum?> ObtenerAsync(ObjectId id, CancellationToken ct);

    Task<bool> ExisteAbiertaAsync(string folioDocumento, string solicitadaPorPersonalUuid, CancellationToken ct);

    Task InsertarAsync(SolicitudAddendum solicitud, CancellationToken ct);

    Task ReemplazarAsync(SolicitudAddendum solicitud, CancellationToken ct);
}

public interface ISolicitudesAddendumLectura
{
    Task<IReadOnlyList<SolicitudAddendum>> ListarAsync(string? estado, string? solicitadaPorPersonalUuid, CancellationToken ct);
}

public interface IAccesosEmergenciaRepositorio
{
    Task<AccesoEmergencia?> ObtenerAsync(ObjectId id, CancellationToken ct);

    Task<bool> TieneVigenteAsync(string pacienteUuid, string personalUuid, DateTime ahoraUtc, CancellationToken ct);

    Task InsertarAsync(AccesoEmergencia acceso, CancellationToken ct);

    Task ReemplazarAsync(AccesoEmergencia acceso, CancellationToken ct);
}

public interface IAccesosEmergenciaLectura
{
    Task<IReadOnlyList<AccesoEmergencia>> ListarAsync(string? estadoRevision, CancellationToken ct);
}

public interface ISolicitudesInstanciaRepositorio
{
    Task<SolicitudInstancia?> ObtenerAsync(ObjectId id, CancellationToken ct);

    Task InsertarAsync(SolicitudInstancia solicitud, CancellationToken ct);

    Task ReemplazarAsync(SolicitudInstancia solicitud, CancellationToken ct);
}

public interface ISolicitudesInstanciaLectura
{
    Task<IReadOnlyList<SolicitudInstancia>> ListarAsync(string? estado, CancellationToken ct);
}

public interface IDepuracionesRepositorio
{
    Task InsertarAsync(Depuracion depuracion, CancellationToken ct);
}

public interface IRespaldosRepositorio
{
    Task<Respaldo?> ObtenerAsync(ObjectId id, CancellationToken ct);

    Task InsertarAsync(Respaldo respaldo, CancellationToken ct);

    Task ReemplazarAsync(Respaldo respaldo, CancellationToken ct);
}

public interface IRespaldosLectura
{
    Task<IReadOnlyList<Respaldo>> ListarAsync(int limite, CancellationToken ct);
}

/// <summary>Un renglón de reporte agregado (sin identidad de pacientes).</summary>
public sealed record ConteoPorClave(string Clave, string? Descripcion, long Total);

/// <summary>Consultas agregadas para CU-30. Lee de la réplica.</summary>
public interface IReportesLectura
{
    Task<IReadOnlyList<ConteoPorClave>> ExpedientesAbiertosPorEstadoAsync(DateTime desdeUtc, DateTime hastaUtc, CancellationToken ct);

    /// <summary>Documentos clínicos firmados por módulo de origen; fechas ISO, <paramref name="hasta"/> exclusivo.</summary>
    Task<IReadOnlyList<ConteoPorClave>> AtencionesPorServicioAsync(string desde, string hasta, CancellationToken ct);

    Task<IReadOnlyList<ConteoPorClave>> DiagnosticosFrecuentesAsync(string desde, string hasta, int limite, CancellationToken ct);

    /// <summary>Cuántos expedientes abiertos en el periodo carecen de cada dato.</summary>
    Task<IReadOnlyList<ConteoPorClave>> ExpedientesIncompletosAsync(DateTime desdeUtc, DateTime hastaUtc, CancellationToken ct);
}

/// <summary>Resultado de generar o restaurar un respaldo (CU-23).</summary>
public sealed record ResultadoRespaldo(bool Exito, string Ruta, long TamanoBytes, string Sha256, string? Error);

public sealed record ResultadoRestauracion(bool Exito, bool IntegridadVerificada, string? Error);

/// <summary>Genera y restaura respaldos lógicos de la base (CU-23).</summary>
public interface IServicioRespaldos
{
    Task<ResultadoRespaldo> GenerarAsync(CancellationToken ct);

    Task<ResultadoRestauracion> RestaurarAsync(Respaldo respaldo, CancellationToken ct);
}

/// <summary>Datos para la copia certificada en PDF (CU-28).</summary>
public sealed record CopiaExpediente(
    string FolioCopia,
    string GeneradaEn,
    SolicitudInstancia Solicitud,
    Paciente Paciente,
    IReadOnlyList<Documento> Documentos);

public interface IGeneradorPdf
{
    byte[] GenerarCopia(CopiaExpediente copia);
}
