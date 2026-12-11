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
using AddendumEntidad = TAIH_ExpedienteClinico.Domain.Entidades.Addendum;

namespace TAIH_ExpedienteClinico.Application.Features.Addenda;

// CU-26: solicita el AUTOR de la nota firmada; autoriza o rechaza el RESPONSABLE; captura el AUTOR.
// El documento original nunca cambia: el addendum se agrega a documentos.addenda.

public sealed record SolicitudAddendumDto(
    string Id,
    string FolioDocumento,
    string PacienteUuid,
    string SolicitadaPorPersonalUuid,
    string Motivo,
    string Estado,
    string? ResueltaPorPersonalUuid,
    string? MotivoRechazo,
    string CreadoEn,
    string? ResueltaEn);

public static class MapeoSolicitudAddendum
{
    public static SolicitudAddendumDto ADto(SolicitudAddendum s, IReloj reloj) => new(
        s.Id.ToString(), s.FolioDocumento, s.PacienteUuid, s.SolicitadaPorPersonalUuid, s.Motivo, s.Estado,
        s.ResueltaPorPersonalUuid, s.MotivoRechazo, reloj.ALocal(s.CreadoEn), s.ResueltaEn is { } r ? reloj.ALocal(r) : null);
}

public static class ReglasAddendum
{
    public const int LongitudMaximaTexto = 4000;

    public static bool EsIdValido(string? id) => ObjectId.TryParse(id, out _);
}

public sealed record SolicitarAddendumCommand
    : IRequest<Result<SolicitudAddendumDto>>, IRequiereAutorizacion
{
    [JsonIgnore] public string FolioDocumento { get; init; } = string.Empty;

    public string? Motivo { get; init; }

    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.AddendumSolicitar];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => [];
}

public sealed class SolicitarAddendumValidator : AbstractValidator<SolicitarAddendumCommand>
{
    public SolicitarAddendumValidator()
    {
        RuleFor(c => c.FolioDocumento).NotEmpty().MaximumLength(Formatos.LongitudMaximaFolio);
        RuleFor(c => c.Motivo).NotEmpty().MaximumLength(ReglasAddendum.LongitudMaximaTexto);
    }
}

public sealed class SolicitarAddendumHandler(
    IDocumentosRepositorio documentos,
    IPacientesRepositorio pacientes,
    ISolicitudesAddendumRepositorio solicitudes,
    IUsuarioActual usuario,
    IReloj reloj)
    : IRequestHandler<SolicitarAddendumCommand, Result<SolicitudAddendumDto>>
{
    public async Task<Result<SolicitudAddendumDto>> Handle(SolicitarAddendumCommand request, CancellationToken cancellationToken)
    {
        var documento = await documentos.ObtenerPorFolioAsync(request.FolioDocumento, cancellationToken);
        if (documento is null)
        {
            return Errores.DocumentoNoEncontrado(request.FolioDocumento);
        }

        if (documento.AutorPersonalUuid != usuario.PersonalUuid)
        {
            return Errores.NoEsAutor();
        }

        if (documento.Estado != EstadosDocumento.Firmado)
        {
            return Errores.EstadoInvalido("Solo se solicita addendum sobre una nota FIRMADA; un borrador se edita directamente.");
        }

        var paciente = await pacientes.ObtenerPorUuidAsync(documento.PacienteUuid, cancellationToken);
        var noEditable = ErroresExpediente.SiNoEditable(paciente!);
        if (noEditable is not null)
        {
            return noEditable;
        }

        if (await solicitudes.ExisteAbiertaAsync(documento.FolioDocumento, usuario.PersonalUuid!, cancellationToken))
        {
            return Errores.Duplicado("Ya tiene una solicitud de addendum pendiente o autorizada para este documento.");
        }

        var solicitud = new SolicitudAddendum
        {
            FolioDocumento = documento.FolioDocumento,
            PacienteUuid = documento.PacienteUuid,
            SolicitadaPorPersonalUuid = usuario.PersonalUuid!,
            Motivo = request.Motivo!.Trim(),
            Estado = EstadosSolicitudAddendum.Pendiente,
            CreadoEn = reloj.AhoraUtc
        };
        await solicitudes.InsertarAsync(solicitud, cancellationToken);

        return Result<SolicitudAddendumDto>.Creado(MapeoSolicitudAddendum.ADto(solicitud, reloj));
    }
}

/// <summary>Resolución del Responsable: autoriza (sin motivo) o rechaza (motivo obligatorio).</summary>
public sealed record ResolverAddendumCommand
    : IRequest<Result<SolicitudAddendumDto>>, IRequiereAutorizacion
{
    [JsonIgnore] public string SolicitudId { get; init; } = string.Empty;
    [JsonIgnore] public bool Autorizar { get; init; }

    public string? MotivoRechazo { get; init; }

    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.AddendumAutorizar];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => [];
}

public sealed class ResolverAddendumValidator : AbstractValidator<ResolverAddendumCommand>
{
    public ResolverAddendumValidator()
    {
        RuleFor(c => c.SolicitudId).Must(ReglasAddendum.EsIdValido).WithMessage("Id de solicitud inválido.");
        RuleFor(c => c.MotivoRechazo).NotEmpty().MaximumLength(ReglasAddendum.LongitudMaximaTexto)
            .When(c => !c.Autorizar)
            .WithMessage("El rechazo exige motivo.");
    }
}

public sealed class ResolverAddendumHandler(
    ISolicitudesAddendumRepositorio solicitudes,
    IUsuarioActual usuario,
    IReloj reloj)
    : IRequestHandler<ResolverAddendumCommand, Result<SolicitudAddendumDto>>
{
    public async Task<Result<SolicitudAddendumDto>> Handle(ResolverAddendumCommand request, CancellationToken cancellationToken)
    {
        var solicitud = await solicitudes.ObtenerAsync(ObjectId.Parse(request.SolicitudId), cancellationToken);
        if (solicitud is null)
        {
            return Errores.RecursoNoEncontrado("Solicitud de addendum", request.SolicitudId);
        }

        if (solicitud.Estado != EstadosSolicitudAddendum.Pendiente)
        {
            return Errores.EstadoInvalido($"La solicitud ya está {solicitud.Estado}.");
        }

        solicitud.Estado = request.Autorizar ? EstadosSolicitudAddendum.Autorizada : EstadosSolicitudAddendum.Rechazada;
        solicitud.MotivoRechazo = request.Autorizar ? null : request.MotivoRechazo!.Trim();
        solicitud.ResueltaPorPersonalUuid = usuario.PersonalUuid;
        solicitud.ResueltaEn = reloj.AhoraUtc;
        await solicitudes.ReemplazarAsync(solicitud, cancellationToken);

        return Result<SolicitudAddendumDto>.Exito(MapeoSolicitudAddendum.ADto(solicitud, reloj));
    }
}

/// <summary>El autor captura el texto del addendum ya autorizado.</summary>
public sealed record CapturarAddendumCommand
    : IRequest<Result<AddendumDto>>, IRequiereAutorizacion
{
    [JsonIgnore] public string SolicitudId { get; init; } = string.Empty;

    public string? Texto { get; init; }

    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.AddendumSolicitar];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => [];
}

public sealed class CapturarAddendumValidator : AbstractValidator<CapturarAddendumCommand>
{
    public CapturarAddendumValidator()
    {
        RuleFor(c => c.SolicitudId).Must(ReglasAddendum.EsIdValido).WithMessage("Id de solicitud inválido.");
        RuleFor(c => c.Texto).NotEmpty().MaximumLength(ReglasAddendum.LongitudMaximaTexto);
    }
}

public sealed class CapturarAddendumHandler(
    ISolicitudesAddendumRepositorio solicitudes,
    IDocumentosRepositorio documentos,
    IUnidadDeTrabajo unidadDeTrabajo,
    IUsuarioActual usuario,
    IReloj reloj)
    : IRequestHandler<CapturarAddendumCommand, Result<AddendumDto>>
{
    public async Task<Result<AddendumDto>> Handle(CapturarAddendumCommand request, CancellationToken cancellationToken)
    {
        var solicitud = await solicitudes.ObtenerAsync(ObjectId.Parse(request.SolicitudId), cancellationToken);
        if (solicitud is null)
        {
            return Errores.RecursoNoEncontrado("Solicitud de addendum", request.SolicitudId);
        }

        if (solicitud.SolicitadaPorPersonalUuid != usuario.PersonalUuid)
        {
            return Errores.NoEsAutor();
        }

        if (solicitud.Estado != EstadosSolicitudAddendum.Autorizada)
        {
            return Errores.EstadoInvalido($"La solicitud está {solicitud.Estado}; solo se captura una AUTORIZADA.");
        }

        var addendum = new AddendumEntidad
        {
            AddendumId = Guid.NewGuid(),
            Texto = request.Texto!.Trim(),
            AutorPersonalUuid = usuario.PersonalUuid!,
            AutorizadoPorPersonalUuid = solicitud.ResueltaPorPersonalUuid ?? string.Empty,
            SolicitudId = solicitud.Id,
            FechaHora = reloj.AhoraUtc,
            Motivo = solicitud.Motivo
        };
        solicitud.Estado = EstadosSolicitudAddendum.Capturada;

        await unidadDeTrabajo.EjecutarAsync(async ct =>
        {
            await documentos.AgregarAddendumAsync(solicitud.FolioDocumento, addendum, ct);
            await solicitudes.ReemplazarAsync(solicitud, ct);
        }, cancellationToken);

        return Result<AddendumDto>.Creado(MapeoDocumento.ADto(addendum, reloj));
    }
}

/// <summary>Lista solicitudes: el Responsable ve todas; el autor solo las suyas.</summary>
public sealed record ListarSolicitudesAddendumQuery(string? Estado)
    : IRequest<Result<IReadOnlyList<SolicitudAddendumDto>>>, IRequiereAutorizacion
{
    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.AddendumAutorizar, Permisos.AddendumSolicitar];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => [];
}

public sealed class ListarSolicitudesAddendumValidator : AbstractValidator<ListarSolicitudesAddendumQuery>
{
    public ListarSolicitudesAddendumValidator() =>
        RuleFor(q => q.Estado).EnCatalogo(EstadosSolicitudAddendum.Todos).When(q => !string.IsNullOrEmpty(q.Estado));
}

public sealed class ListarSolicitudesAddendumHandler(
    ISolicitudesAddendumLectura solicitudes,
    IUsuarioActual usuario,
    IMapaPermisos mapaPermisos,
    IReloj reloj)
    : IRequestHandler<ListarSolicitudesAddendumQuery, Result<IReadOnlyList<SolicitudAddendumDto>>>
{
    public async Task<Result<IReadOnlyList<SolicitudAddendumDto>>> Handle(ListarSolicitudesAddendumQuery request, CancellationToken cancellationToken)
    {
        var veTodas = mapaPermisos.PermisosDe(usuario.Roles).Contains(Permisos.AddendumAutorizar);
        var lista = await solicitudes.ListarAsync(
            string.IsNullOrEmpty(request.Estado) ? null : request.Estado,
            veTodas ? null : usuario.PersonalUuid ?? string.Empty,
            cancellationToken);

        return Result<IReadOnlyList<SolicitudAddendumDto>>.Exito(lista.Select(s => MapeoSolicitudAddendum.ADto(s, reloj)).ToList());
    }
}
