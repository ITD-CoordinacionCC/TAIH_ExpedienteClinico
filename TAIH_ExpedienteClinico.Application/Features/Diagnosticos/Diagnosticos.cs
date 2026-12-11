using System.Text.Json.Serialization;
using FluentValidation;
using MediatR;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;
using TAIH_ExpedienteClinico.Application.Comun.Resultados;
using TAIH_ExpedienteClinico.Application.Comun.Seguridad;
using TAIH_ExpedienteClinico.Application.Comun.Validacion;
using TAIH_ExpedienteClinico.Application.Features.Documentos;
using TAIH_ExpedienteClinico.Domain.Entidades;
using TAIH_ExpedienteClinico.Domain.Reglas;

namespace TAIH_ExpedienteClinico.Application.Features.Diagnosticos;

public sealed record DiagnosticoDto(
    string Id,
    string PacienteUuid,
    string? CodigoCie10,
    string Descripcion,
    bool Cronico,
    bool Vigente,
    bool EnRevision,
    string Fecha);

public sealed record Cie10Dto(string Codigo, string Descripcion);

/// <summary>
/// CU-09. Registro manual de un padecimiento crónico. Si el código no está en el catálogo CIE-10 se guarda
/// como texto libre con <c>enRevision=true</c> (flujo 1a).
/// </summary>
public sealed record RegistrarPadecimientoCronicoCommand
    : IRequest<Result<DiagnosticoDto>>, IRequiereAutorizacion, IPeticionDePaciente
{
    [JsonIgnore] public string PacienteUuid { get; init; } = string.Empty;

    public string? CodigoCie10 { get; init; }
    public string? Descripcion { get; init; }

    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.NotaMedicaEscribir];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => [];
}

public sealed class RegistrarPadecimientoCronicoValidator : AbstractValidator<RegistrarPadecimientoCronicoCommand>
{
    public const int LongitudMaximaDescripcion = 300;

    public RegistrarPadecimientoCronicoValidator()
    {
        RuleFor(c => c.PacienteUuid).EsUuidValido();
        RuleFor(c => c)
            .Must(c => !string.IsNullOrWhiteSpace(c.CodigoCie10) || !string.IsNullOrWhiteSpace(c.Descripcion))
            .OverridePropertyName("descripcion")
            .WithMessage("Indique codigoCie10 o descripcion.");
        RuleFor(c => c.Descripcion).MaximumLength(LongitudMaximaDescripcion);
        RuleFor(c => c.CodigoCie10).MaximumLength(10);
    }
}

public sealed class RegistrarPadecimientoCronicoHandler(
    IPacientesRepositorio pacientes,
    IDiagnosticosRepositorio diagnosticos,
    ICatalogoCie10Lectura catalogo,
    IReloj reloj)
    : IRequestHandler<RegistrarPadecimientoCronicoCommand, Result<DiagnosticoDto>>
{
    public async Task<Result<DiagnosticoDto>> Handle(RegistrarPadecimientoCronicoCommand request, CancellationToken cancellationToken)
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

        var codigo = request.CodigoCie10?.Trim().ToUpperInvariant();
        var enCatalogo = string.IsNullOrEmpty(codigo) ? null : await catalogo.ObtenerAsync(codigo, cancellationToken);

        // Un crónico capturado a mano no es "diagnóstico vigente" de una atención: vigente=false para no duplicarlo en EXP-4.
        var diagnostico = new Diagnostico
        {
            PacienteUuid = request.PacienteUuid,
            CodigoCie10 = enCatalogo?.Codigo,
            Descripcion = string.IsNullOrWhiteSpace(request.Descripcion)
                ? enCatalogo?.Descripcion ?? codigo!
                : request.Descripcion.Trim(),
            DescripcionNormalizada = TextoNormalizado.ParaBusqueda(string.IsNullOrWhiteSpace(request.Descripcion)
                ? enCatalogo?.Descripcion ?? codigo!
                : request.Descripcion.Trim()),
            Cronico = true,
            Vigente = false,
            EnRevision = enCatalogo is null,
            Fecha = reloj.HoyLocal.ToString(Formatos.FormatoFecha),
            FolioDocumento = null,
            CreadoEn = reloj.AhoraUtc
        };

        await diagnosticos.InsertarAsync(diagnostico, cancellationToken);
        return Result<DiagnosticoDto>.Creado(MapeoDiagnostico.ADto(diagnostico));
    }
}

/// <summary>Búsqueda en el catálogo CIE-10 por código (prefijo) o descripción.</summary>
public sealed record BuscarCie10Query(string? Q)
    : IRequest<Result<IReadOnlyList<Cie10Dto>>>, IRequiereAutorizacion
{
    public const int MaximoResultados = 20;

    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario =>
        [Permisos.NotaMedicaEscribir, Permisos.HistoriaEscribir, Permisos.FallecimientoRegistrar];

    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => [];
}

public sealed class BuscarCie10Validator : AbstractValidator<BuscarCie10Query>
{
    public BuscarCie10Validator() =>
        RuleFor(q => q.Q).NotEmpty().MinimumLength(2).MaximumLength(100).OverridePropertyName("q");
}

public sealed class BuscarCie10Handler(ICatalogoCie10Lectura catalogo)
    : IRequestHandler<BuscarCie10Query, Result<IReadOnlyList<Cie10Dto>>>
{
    public async Task<Result<IReadOnlyList<Cie10Dto>>> Handle(BuscarCie10Query request, CancellationToken cancellationToken)
    {
        var encontrados = await catalogo.BuscarAsync(request.Q!.Trim(), BuscarCie10Query.MaximoResultados, cancellationToken);
        return Result<IReadOnlyList<Cie10Dto>>.Exito(encontrados.Select(c => new Cie10Dto(c.Codigo, c.Descripcion)).ToList());
    }
}

public static class MapeoDiagnostico
{
    public static DiagnosticoDto ADto(Diagnostico d) =>
        new(d.Id.ToString(), d.PacienteUuid, d.CodigoCie10, d.Descripcion, d.Cronico, d.Vigente, d.EnRevision, d.Fecha);
}

/// <summary>Diagnósticos del paciente (vigentes, no vigentes y crónicos) con su id, para poder actualizarlos (13.8).</summary>
public sealed record ListarDiagnosticosQuery(string PacienteUuid)
    : IRequest<Result<IReadOnlyList<DiagnosticoDto>>>, IRequiereAutorizacion, IPeticionDePaciente
{
    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.NotaMedicaEscribir, Permisos.DocumentoLeer];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => [];
}

public sealed class ListarDiagnosticosValidator : AbstractValidator<ListarDiagnosticosQuery>
{
    public ListarDiagnosticosValidator() => RuleFor(q => q.PacienteUuid).EsUuidValido();
}

public sealed class ListarDiagnosticosHandler(IPacientesLectura pacientes, IDiagnosticosLectura diagnosticos)
    : IRequestHandler<ListarDiagnosticosQuery, Result<IReadOnlyList<DiagnosticoDto>>>
{
    public async Task<Result<IReadOnlyList<DiagnosticoDto>>> Handle(ListarDiagnosticosQuery request, CancellationToken cancellationToken)
    {
        if (await pacientes.ObtenerPorUuidAsync(request.PacienteUuid, cancellationToken) is null)
        {
            return Errores.PacienteNoEncontrado(request.PacienteUuid);
        }

        var lista = await diagnosticos.ListarAsync(request.PacienteUuid, cancellationToken);
        return Result<IReadOnlyList<DiagnosticoDto>>.Exito(lista.Select(MapeoDiagnostico.ADto).ToList());
    }
}

/// <summary>
/// CLAUDE.md 13.8. Un diagnóstico deja de ser vigente solo por acción manual del médico (<c>{ "vigente": false }</c>),
/// y se marca como crónico con <c>{ "cronico": true }</c>. Nada lo cambia automáticamente.
/// </summary>
public sealed record ActualizarDiagnosticoCommand
    : IRequest<Result<DiagnosticoDto>>, IRequiereAutorizacion, IPeticionDePaciente
{
    [JsonIgnore] public string PacienteUuid { get; init; } = string.Empty;
    [JsonIgnore] public string DiagnosticoId { get; init; } = string.Empty;

    public bool? Vigente { get; init; }
    public bool? Cronico { get; init; }

    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.NotaMedicaEscribir];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => [];
}

public sealed class ActualizarDiagnosticoValidator : AbstractValidator<ActualizarDiagnosticoCommand>
{
    public ActualizarDiagnosticoValidator()
    {
        RuleFor(c => c.PacienteUuid).EsUuidValido();
        RuleFor(c => c).Must(c => c.Vigente is not null || c.Cronico is not null)
            .WithMessage("Indique vigente o cronico.").OverridePropertyName("cuerpo");
    }
}

public sealed class ActualizarDiagnosticoHandler(IPacientesRepositorio pacientes, IDiagnosticosRepositorio diagnosticos)
    : IRequestHandler<ActualizarDiagnosticoCommand, Result<DiagnosticoDto>>
{
    public async Task<Result<DiagnosticoDto>> Handle(ActualizarDiagnosticoCommand request, CancellationToken cancellationToken)
    {
        var paciente = await pacientes.ObtenerPorUuidAsync(request.PacienteUuid, cancellationToken);
        if (paciente is null)
        {
            return Errores.PacienteNoEncontrado(request.PacienteUuid);
        }

        var diagnostico = await diagnosticos.ObtenerPorIdAsync(request.PacienteUuid, request.DiagnosticoId, cancellationToken);
        if (diagnostico is null)
        {
            return Errores.RecursoNoEncontrado("Diagnóstico", request.DiagnosticoId);
        }

        if (ErroresExpediente.SiNoEditable(paciente) is { } noEditable)
        {
            return noEditable;
        }

        diagnostico.Vigente = request.Vigente ?? diagnostico.Vigente;
        diagnostico.Cronico = request.Cronico ?? diagnostico.Cronico;
        await diagnosticos.ReemplazarAsync(diagnostico, cancellationToken);
        return Result<DiagnosticoDto>.Exito(MapeoDiagnostico.ADto(diagnostico));
    }
}
