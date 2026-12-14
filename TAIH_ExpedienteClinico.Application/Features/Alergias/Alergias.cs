using System.Text.Json.Serialization;
using FluentValidation;
using MediatR;
using MongoDB.Bson;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;
using TAIH_ExpedienteClinico.Application.Comun.Resultados;
using TAIH_ExpedienteClinico.Application.Comun.Seguridad;
using TAIH_ExpedienteClinico.Application.Comun.Validacion;
using TAIH_ExpedienteClinico.Application.Features.Documentos;
using TAIH_ExpedienteClinico.Domain.Catalogos;
using TAIH_ExpedienteClinico.Domain.Entidades;
using TAIH_ExpedienteClinico.Domain.Reglas;

namespace TAIH_ExpedienteClinico.Application.Features.Alergias;

public sealed record AlergiaDto(
    string Id,
    string PacienteUuid,
    string Sustancia,
    string? Reaccion,
    string Gravedad,
    bool Activa,
    string RegistradaPorPersonalUuid,
    string? FolioDocumentoOrigen,
    string CreadoEn,
    string ActualizadoEn);

public static class MapeoAlergia
{
    public static AlergiaDto ADto(Alergia a, IReloj reloj) => new(
        a.Id.ToString(), a.PacienteUuid, a.Sustancia, a.Reaccion, a.Gravedad, a.Activa,
        a.RegistradaPorPersonalUuid, a.FolioDocumentoOrigen, reloj.ALocal(a.CreadoEn), reloj.ALocal(a.ActualizadoEn));
}

/// <summary>
/// CU-07. El médico registra una alergia (incluido el aviso de reacción adversa que Farmacia le da).
/// Si la sustancia ya existía inactiva, se reactiva con los datos nuevos (200); si está activa, 409.
/// </summary>
public sealed record RegistrarAlergiaCommand
    : IRequest<Result<AlergiaDto>>, IRequiereAutorizacion, IPeticionDePaciente
{
    [JsonIgnore] public string PacienteUuid { get; init; } = string.Empty;

    public string? Sustancia { get; init; }
    public string? Reaccion { get; init; }
    public string? Gravedad { get; init; }
    public string? FolioDocumentoOrigen { get; init; }

    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.HistoriaEscribir];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => [];
}

public sealed class RegistrarAlergiaValidator : AbstractValidator<RegistrarAlergiaCommand>
{
    public const int LongitudMaximaSustancia = 200;
    public const int LongitudMaximaReaccion = 500;

    public RegistrarAlergiaValidator()
    {
        RuleFor(c => c.PacienteUuid).EsUuidValido();
        RuleFor(c => c.Sustancia).NotEmpty().MaximumLength(LongitudMaximaSustancia);
        RuleFor(c => c.Reaccion).MaximumLength(LongitudMaximaReaccion);
        RuleFor(c => c.Gravedad).EnCatalogo(GravedadesAlergia.Todos);
        RuleFor(c => c.FolioDocumentoOrigen).MaximumLength(Formatos.LongitudMaximaFolio);
    }
}

public sealed class RegistrarAlergiaHandler(
    IPacientesRepositorio pacientes,
    IAlergiasRepositorio alergias,
    IUsuarioActual usuario,
    IReloj reloj)
    : IRequestHandler<RegistrarAlergiaCommand, Result<AlergiaDto>>
{
    public async Task<Result<AlergiaDto>> Handle(RegistrarAlergiaCommand request, CancellationToken cancellationToken)
    {
        var paciente = await pacientes.ObtenerPorUuidAsync(request.PacienteUuid, cancellationToken);
        if (paciente is null)
        {
            return Errores.PacienteNoEncontrado(request.PacienteUuid);
        }

        var restriccion = ErroresExpediente.PorRestriccion(paciente);
        if (restriccion is not null)
        {
            return restriccion;
        }

        var sustancia = request.Sustancia!.Trim();
        var normalizada = TextoNormalizado.ParaComparar(sustancia);
        var ahora = reloj.AhoraUtc;
        var existente = await alergias.ObtenerPorSustanciaAsync(request.PacienteUuid, normalizada, cancellationToken);

        if (existente is { Activa: true })
        {
            return Errores.Duplicado($"El paciente ya tiene registrada la alergia a {existente.Sustancia}.");
        }

        if (existente is not null)
        {
            existente.Sustancia = sustancia;
            existente.Reaccion = request.Reaccion;
            existente.Gravedad = request.Gravedad!;
            existente.Activa = true;
            existente.RegistradaPorPersonalUuid = usuario.PersonalUuid ?? string.Empty;
            existente.FolioDocumentoOrigen = request.FolioDocumentoOrigen;
            existente.ActualizadoEn = ahora;
            await alergias.ReemplazarAsync(existente, cancellationToken);
            return Result<AlergiaDto>.Exito(MapeoAlergia.ADto(existente, reloj));
        }

        var alergia = new Alergia
        {
            PacienteUuid = request.PacienteUuid,
            Sustancia = sustancia,
            SustanciaNormalizada = normalizada,
            Reaccion = request.Reaccion,
            Gravedad = request.Gravedad!,
            Activa = true,
            RegistradaPorPersonalUuid = usuario.PersonalUuid ?? string.Empty,
            FolioDocumentoOrigen = request.FolioDocumentoOrigen,
            CreadoEn = ahora,
            ActualizadoEn = ahora
        };

        try
        {
            await alergias.InsertarAsync(alergia, cancellationToken);
        }
        catch (RegistroDuplicadoException)
        {
            return Errores.Duplicado($"El paciente ya tiene registrada la alergia a {sustancia}.");
        }

        return Result<AlergiaDto>.Creado(MapeoAlergia.ADto(alergia, reloj));
    }
}

/// <summary>CU-07. Una alergia no se borra: se inactiva (<c>{ "activa": false }</c>).</summary>
public sealed record InactivarAlergiaCommand
    : IRequest<Result<AlergiaDto>>, IRequiereAutorizacion, IPeticionDePaciente
{
    [JsonIgnore] public string PacienteUuid { get; init; } = string.Empty;
    [JsonIgnore] public string AlergiaId { get; init; } = string.Empty;

    public bool? Activa { get; init; }

    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.HistoriaEscribir];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => [];
}

public sealed class InactivarAlergiaValidator : AbstractValidator<InactivarAlergiaCommand>
{
    public InactivarAlergiaValidator()
    {
        RuleFor(c => c.PacienteUuid).EsUuidValido();
        RuleFor(c => c.AlergiaId).Must(id => ObjectId.TryParse(id, out _)).WithMessage("Id de alergia inválido.");
        RuleFor(c => c.Activa).Equal(false).WithMessage("Solo se permite inactivar: envíe { \"activa\": false }.");
    }
}

public sealed class InactivarAlergiaHandler(
    IPacientesRepositorio pacientes,
    IAlergiasRepositorio alergias,
    IReloj reloj)
    : IRequestHandler<InactivarAlergiaCommand, Result<AlergiaDto>>
{
    public async Task<Result<AlergiaDto>> Handle(InactivarAlergiaCommand request, CancellationToken cancellationToken)
    {
        var alergia = await alergias.ObtenerPorIdAsync(ObjectId.Parse(request.AlergiaId), cancellationToken);
        if (alergia is null || alergia.PacienteUuid != request.PacienteUuid)
        {
            return Errores.RecursoNoEncontrado("Alergia", request.AlergiaId);
        }

        var paciente = await pacientes.ObtenerPorUuidAsync(request.PacienteUuid, cancellationToken);
        var noEditable = ErroresExpediente.SiNoEditable(paciente!);
        if (noEditable is not null)
        {
            return noEditable;
        }

        if (alergia.Activa)
        {
            alergia.Activa = false;
            alergia.ActualizadoEn = reloj.AhoraUtc;
            await alergias.ReemplazarAsync(alergia, cancellationToken);
        }

        return Result<AlergiaDto>.Exito(MapeoAlergia.ADto(alergia, reloj));
    }
}

/// <summary>Lista las alergias del paciente (activas e inactivas) para la interfaz del médico.</summary>
public sealed record ListarAlergiasQuery(string PacienteUuid)
    : IRequest<Result<IReadOnlyList<AlergiaDto>>>, IRequiereAutorizacion, IPeticionDePaciente
{
    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.HistoriaEscribir, Permisos.ResumenLeer];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => [];
}

public sealed class ListarAlergiasValidator : AbstractValidator<ListarAlergiasQuery>
{
    public ListarAlergiasValidator() => RuleFor(q => q.PacienteUuid).EsUuidValido();
}

public sealed class ListarAlergiasHandler(IPacientesLectura pacientes, IAlergiasLectura alergias, IReloj reloj)
    : IRequestHandler<ListarAlergiasQuery, Result<IReadOnlyList<AlergiaDto>>>
{
    public async Task<Result<IReadOnlyList<AlergiaDto>>> Handle(ListarAlergiasQuery request, CancellationToken cancellationToken)
    {
        if (await pacientes.ObtenerPorUuidAsync(request.PacienteUuid, cancellationToken) is null)
        {
            return Errores.PacienteNoEncontrado(request.PacienteUuid);
        }

        var lista = await alergias.ListarAsync(request.PacienteUuid, soloActivas: false, cancellationToken);
        return Result<IReadOnlyList<AlergiaDto>>.Exito(lista.Select(a => MapeoAlergia.ADto(a, reloj)).ToList());
    }
}
