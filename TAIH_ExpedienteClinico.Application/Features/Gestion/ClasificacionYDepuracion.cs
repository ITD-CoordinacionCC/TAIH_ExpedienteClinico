using System.Text.Json.Serialization;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Options;
using TAIH_ExpedienteClinico.Application.Comun;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;
using TAIH_ExpedienteClinico.Application.Comun.Resultados;
using TAIH_ExpedienteClinico.Application.Comun.Seguridad;
using TAIH_ExpedienteClinico.Application.Comun.Validacion;
using TAIH_ExpedienteClinico.Domain.Catalogos;
using TAIH_ExpedienteClinico.Domain.Entidades;
using TAIH_ExpedienteClinico.Domain.Reglas;

namespace TAIH_ExpedienteClinico.Application.Features.Gestion;

/// <summary>Expediente candidato a pasar a PASIVO (CU-22) o a depuración (CU-24).</summary>
public sealed record ExpedienteCandidatoDto(
    string PacienteUuid,
    string NumeroExpediente,
    string NombreCompleto,
    string EstadoExpediente,
    string UltimaActividad,
    int DiasSinActividad);

public static class MapeoCandidato
{
    public const int MaximoCandidatos = 500;

    public static ExpedienteCandidatoDto ADto(Paciente p, IReloj reloj) => new(
        p.PacienteUuid, p.NumeroExpediente, p.NombreCompleto, p.EstadoExpediente,
        reloj.ALocal(p.UltimaActividad), (int)(reloj.AhoraUtc - p.UltimaActividad).TotalDays);
}

/// <summary>CU-22. El sistema propone los ACTIVO sin actividad en <c>Expediente:DiasParaPasivo</c> días.</summary>
public sealed record ProponerPasivosQuery
    : IRequest<Result<IReadOnlyList<ExpedienteCandidatoDto>>>, IRequiereAutorizacion
{
    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.Clasificar];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => [];
}

public sealed class ProponerPasivosHandler(IPacientesLectura pacientes, IReloj reloj, IOptions<ExpedienteOpciones> opciones)
    : IRequestHandler<ProponerPasivosQuery, Result<IReadOnlyList<ExpedienteCandidatoDto>>>
{
    public async Task<Result<IReadOnlyList<ExpedienteCandidatoDto>>> Handle(ProponerPasivosQuery request, CancellationToken cancellationToken)
    {
        var limite = reloj.AhoraUtc.AddDays(-opciones.Value.DiasParaPasivo);
        var lista = await pacientes.ListarSinActividadAsync(limite, [EstadosExpediente.Activo], MapeoCandidato.MaximoCandidatos, cancellationToken);
        return Result<IReadOnlyList<ExpedienteCandidatoDto>>.Exito(lista.Select(p => MapeoCandidato.ADto(p, reloj)).ToList());
    }
}

/// <summary>CU-22. El Responsable confirma: pasan a PASIVO los que siguen sin actividad. Siguen consultables.</summary>
public sealed record ClasificarExpedientesCommand
    : IRequest<Result<ClasificacionDto>>, IRequiereAutorizacion
{
    public IReadOnlyList<string>? PacientesUuid { get; init; }

    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.Clasificar];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => [];
}

public sealed record ClasificacionDto(int Solicitados, long PasadosAPasivo);

public sealed class ClasificarExpedientesValidator : AbstractValidator<ClasificarExpedientesCommand>
{
    public ClasificarExpedientesValidator()
    {
        RuleFor(c => c.PacientesUuid).NotEmpty().Must(l => l!.Count <= MapeoCandidato.MaximoCandidatos)
            .WithMessage($"Máximo {MapeoCandidato.MaximoCandidatos} expedientes por operación.");
        RuleForEach(c => c.PacientesUuid).EsUuidValido();
    }
}

public sealed class ClasificarExpedientesHandler(IPacientesRepositorio pacientes, IReloj reloj, IOptions<ExpedienteOpciones> opciones)
    : IRequestHandler<ClasificarExpedientesCommand, Result<ClasificacionDto>>
{
    public async Task<Result<ClasificacionDto>> Handle(ClasificarExpedientesCommand request, CancellationToken cancellationToken)
    {
        var ahora = reloj.AhoraUtc;
        var uuids = request.PacientesUuid!.Distinct().ToList();
        var actualizados = await pacientes.MarcarPasivosAsync(uuids, ahora.AddDays(-opciones.Value.DiasParaPasivo), ahora, cancellationToken);
        return Result<ClasificacionDto>.Exito(new ClasificacionDto(uuids.Count, actualizados));
    }
}

/// <summary>CU-24. Expedientes con el plazo de conservación cumplido (5 años desde el último acto médico, NOM-004).</summary>
public sealed record ListarCandidatosDepuracionQuery
    : IRequest<Result<IReadOnlyList<ExpedienteCandidatoDto>>>, IRequiereAutorizacion
{
    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.Depurar];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => [];
}

public sealed class ListarCandidatosDepuracionHandler(IPacientesLectura pacientes, IReloj reloj, IOptions<ExpedienteOpciones> opciones)
    : IRequestHandler<ListarCandidatosDepuracionQuery, Result<IReadOnlyList<ExpedienteCandidatoDto>>>
{
    public async Task<Result<IReadOnlyList<ExpedienteCandidatoDto>>> Handle(ListarCandidatosDepuracionQuery request, CancellationToken cancellationToken)
    {
        var limite = reloj.AhoraUtc.AddYears(-opciones.Value.AniosConservacion);
        IReadOnlyCollection<string> estados = [EstadosExpediente.Activo, EstadosExpediente.Pasivo, EstadosExpediente.Bloqueado];
        var lista = await pacientes.ListarSinActividadAsync(limite, estados, MapeoCandidato.MaximoCandidatos, cancellationToken);
        return Result<IReadOnlyList<ExpedienteCandidatoDto>>.Exito(lista.Select(p => MapeoCandidato.ADto(p, reloj)).ToList());
    }
}

/// <summary>
/// CU-24. El Responsable autoriza baja o traslado a archivo histórico; se genera el acta y el expediente pasa a
/// EN_DEPURACION (consultable, no editable). Con proceso legal abierto se excluye. Nada clínico se borra.
/// </summary>
public sealed record RegistrarDepuracionCommand
    : IRequest<Result<DepuracionDto>>, IRequiereAutorizacion, IPeticionDePaciente
{
    public string PacienteUuid { get; init; } = string.Empty;
    public string? Decision { get; init; }
    public bool ProcesoLegalAbierto { get; init; }

    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.Depurar];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => [];
}

public sealed record DepuracionDto(
    string FolioActa,
    string PacienteUuid,
    string UltimoActoMedico,
    int PlazoAnios,
    string Decision,
    string AutorizadaPorPersonalUuid,
    string Fecha,
    string EstadoExpediente);

public sealed class RegistrarDepuracionValidator : AbstractValidator<RegistrarDepuracionCommand>
{
    public RegistrarDepuracionValidator()
    {
        RuleFor(c => c.PacienteUuid).EsUuidValido();
        RuleFor(c => c.Decision).EnCatalogo(DecisionesDepuracion.Todos);
    }
}

public sealed class RegistrarDepuracionHandler(
    IPacientesRepositorio pacientes,
    IDepuracionesRepositorio depuraciones,
    IGeneradorFolios folios,
    IUnidadDeTrabajo unidadDeTrabajo,
    IUsuarioActual usuario,
    IReloj reloj,
    IOptions<ExpedienteOpciones> opciones)
    : IRequestHandler<RegistrarDepuracionCommand, Result<DepuracionDto>>
{
    public async Task<Result<DepuracionDto>> Handle(RegistrarDepuracionCommand request, CancellationToken cancellationToken)
    {
        var paciente = await pacientes.ObtenerPorUuidAsync(request.PacienteUuid, cancellationToken);
        if (paciente is null)
        {
            return Errores.PacienteNoEncontrado(request.PacienteUuid);
        }

        if (request.ProcesoLegalAbierto)
        {
            return Errores.EstadoInvalido("Con proceso legal abierto el expediente se excluye de la depuración.");
        }

        if (paciente.EstadoExpediente == EstadosExpediente.EnDepuracion)
        {
            return Errores.EstadoInvalido("El expediente ya está EN_DEPURACION.");
        }

        var ahora = reloj.AhoraUtc;
        var plazo = opciones.Value.AniosConservacion;
        if (paciente.UltimaActividad > ahora.AddYears(-plazo))
        {
            return Errores.EstadoInvalido($"No se ha cumplido el plazo de {plazo} años desde el último acto médico.");
        }

        var depuracion = new Depuracion
        {
            FolioActa = await folios.SiguienteAsync(Folios.SerieDepuracion, cancellationToken),
            PacienteUuid = paciente.PacienteUuid,
            UltimoActoMedico = reloj.ALocal(paciente.UltimaActividad)[..10],
            PlazoAnios = plazo,
            Decision = request.Decision!,
            AutorizadaPorPersonalUuid = usuario.PersonalUuid ?? string.Empty,
            Fecha = ahora,
            ProcesoLegalAbierto = false
        };
        paciente.EstadoExpediente = EstadosExpediente.EnDepuracion;
        paciente.ActualizadoEn = ahora;

        await unidadDeTrabajo.EjecutarAsync(async ct =>
        {
            await depuraciones.InsertarAsync(depuracion, ct);
            await pacientes.ReemplazarAsync(paciente, ct);
        }, cancellationToken);

        return Result<DepuracionDto>.Creado(new DepuracionDto(
            depuracion.FolioActa, depuracion.PacienteUuid, depuracion.UltimoActoMedico, depuracion.PlazoAnios,
            depuracion.Decision, depuracion.AutorizadaPorPersonalUuid, reloj.ALocal(depuracion.Fecha), paciente.EstadoExpediente));
    }
}
