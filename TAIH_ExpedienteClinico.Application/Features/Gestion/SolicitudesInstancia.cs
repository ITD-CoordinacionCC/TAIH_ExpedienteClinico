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

namespace TAIH_ExpedienteClinico.Application.Features.Gestion;

// CU-28 (absorbe CU-29): el Responsable registra la solicitud de una instancia, la aprueba o rechaza
// y, si la aprueba, genera la copia en PDF con folio y registra la entrega. Sin fundamento → DEVUELTA.

public sealed record SolicitudInstanciaDto(
    string Id,
    string FolioSolicitud,
    string PacienteUuid,
    SolicitanteInstancia Solicitante,
    string Fundamento,
    string FechaSolicitud,
    string Estado,
    string? ResueltaPorPersonalUuid,
    string? MotivoResolucion,
    IReadOnlyList<string> DocumentosIncluidos,
    EntregaDto? Entrega,
    string CreadoEn);

public sealed record EntregaDto(string Fecha, string FolioCopia, string EntregadoPorPersonalUuid);

public static class MapeoSolicitudInstancia
{
    public static SolicitudInstanciaDto ADto(SolicitudInstancia s, IReloj reloj) => new(
        s.Id.ToString(), s.FolioSolicitud, s.PacienteUuid, s.Solicitante, s.Fundamento, s.FechaSolicitud, s.Estado,
        s.ResueltaPorPersonalUuid, s.MotivoResolucion, s.DocumentosIncluidos,
        s.Entrega is { } e ? new EntregaDto(reloj.ALocal(e.Fecha), e.FolioCopia, e.EntregadoPorPersonalUuid) : null,
        reloj.ALocal(s.CreadoEn));

    public static bool EsIdValido(string? id) => ObjectId.TryParse(id, out _);
}

public sealed record RegistrarSolicitudInstanciaCommand
    : IRequest<Result<SolicitudInstanciaDto>>, IRequiereAutorizacion
{
    public string? PacienteUuid { get; init; }
    public SolicitanteInstancia? Solicitante { get; init; }
    public string? Fundamento { get; init; }
    public string? FechaSolicitud { get; init; }

    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.SolicitudAtender];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => [];
}

public sealed class RegistrarSolicitudInstanciaValidator : AbstractValidator<RegistrarSolicitudInstanciaCommand>
{
    public const int LongitudMaxima = 300;

    public RegistrarSolicitudInstanciaValidator()
    {
        RuleFor(c => c.PacienteUuid).EsUuidValido();
        RuleFor(c => c.Solicitante).NotNull();
        RuleFor(c => c.Solicitante!.Nombre).NotEmpty().MaximumLength(LongitudMaxima).When(c => c.Solicitante is not null);
        RuleFor(c => c.Solicitante!.Institucion).NotEmpty().MaximumLength(LongitudMaxima).When(c => c.Solicitante is not null);
        RuleFor(c => c.Fundamento).MaximumLength(4000);
        RuleFor(c => c.FechaSolicitud).EsFechaValida();
    }
}

public sealed class RegistrarSolicitudInstanciaHandler(
    IPacientesRepositorio pacientes,
    ISolicitudesInstanciaRepositorio solicitudes,
    IGeneradorFolios folios,
    IReloj reloj)
    : IRequestHandler<RegistrarSolicitudInstanciaCommand, Result<SolicitudInstanciaDto>>
{
    public async Task<Result<SolicitudInstanciaDto>> Handle(RegistrarSolicitudInstanciaCommand request, CancellationToken cancellationToken)
    {
        if (await pacientes.ObtenerPorUuidAsync(request.PacienteUuid!, cancellationToken) is null)
        {
            return Errores.PacienteNoEncontrado(request.PacienteUuid!);
        }

        var sinFundamento = string.IsNullOrWhiteSpace(request.Fundamento);
        var solicitud = new SolicitudInstancia
        {
            FolioSolicitud = await folios.SiguienteAsync(Folios.SerieSolicitud, cancellationToken),
            PacienteUuid = request.PacienteUuid!,
            Solicitante = new SolicitanteInstancia { Nombre = request.Solicitante!.Nombre.Trim(), Institucion = request.Solicitante.Institucion.Trim() },
            Fundamento = request.Fundamento?.Trim() ?? string.Empty,
            FechaSolicitud = request.FechaSolicitud!,
            Estado = sinFundamento ? EstadosSolicitudInstancia.Devuelta : EstadosSolicitudInstancia.Registrada,
            MotivoResolucion = sinFundamento ? "Falta el fundamento legal de la solicitud." : null,
            CreadoEn = reloj.AhoraUtc
        };
        await solicitudes.InsertarAsync(solicitud, cancellationToken);

        return Result<SolicitudInstanciaDto>.Creado(MapeoSolicitudInstancia.ADto(solicitud, reloj));
    }
}

public sealed record ListarSolicitudesInstanciaQuery(string? Estado)
    : IRequest<Result<IReadOnlyList<SolicitudInstanciaDto>>>, IRequiereAutorizacion
{
    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.SolicitudAtender];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => [];
}

public sealed class ListarSolicitudesInstanciaValidator : AbstractValidator<ListarSolicitudesInstanciaQuery>
{
    public ListarSolicitudesInstanciaValidator() =>
        RuleFor(q => q.Estado).EnCatalogo(EstadosSolicitudInstancia.Todos).When(q => !string.IsNullOrEmpty(q.Estado));
}

public sealed class ListarSolicitudesInstanciaHandler(ISolicitudesInstanciaLectura solicitudes, IReloj reloj)
    : IRequestHandler<ListarSolicitudesInstanciaQuery, Result<IReadOnlyList<SolicitudInstanciaDto>>>
{
    public async Task<Result<IReadOnlyList<SolicitudInstanciaDto>>> Handle(ListarSolicitudesInstanciaQuery request, CancellationToken cancellationToken)
    {
        var lista = await solicitudes.ListarAsync(string.IsNullOrEmpty(request.Estado) ? null : request.Estado, cancellationToken);
        return Result<IReadOnlyList<SolicitudInstanciaDto>>.Exito(lista.Select(s => MapeoSolicitudInstancia.ADto(s, reloj)).ToList());
    }
}

/// <summary>Aprueba (con los documentos a incluir; vacío = todos los no borradores) o rechaza (motivo obligatorio).</summary>
public sealed record ResolverSolicitudInstanciaCommand
    : IRequest<Result<SolicitudInstanciaDto>>, IRequiereAutorizacion
{
    [JsonIgnore] public string SolicitudId { get; init; } = string.Empty;

    public bool? Aprobar { get; init; }
    public string? Motivo { get; init; }
    public IReadOnlyList<string>? DocumentosIncluidos { get; init; }

    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.SolicitudAtender];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => [];
}

public sealed class ResolverSolicitudInstanciaValidator : AbstractValidator<ResolverSolicitudInstanciaCommand>
{
    public ResolverSolicitudInstanciaValidator()
    {
        RuleFor(c => c.SolicitudId).Must(MapeoSolicitudInstancia.EsIdValido).WithMessage("Id de solicitud inválido.");
        RuleFor(c => c.Aprobar).NotNull();
        RuleFor(c => c.Motivo).NotEmpty().When(c => c.Aprobar == false).WithMessage("El rechazo exige motivo.");
        RuleForEach(c => c.DocumentosIncluidos).NotEmpty().MaximumLength(Formatos.LongitudMaximaFolio);
    }
}

public sealed class ResolverSolicitudInstanciaHandler(
    ISolicitudesInstanciaRepositorio solicitudes,
    IDocumentosLectura documentos,
    IUsuarioActual usuario,
    IReloj reloj)
    : IRequestHandler<ResolverSolicitudInstanciaCommand, Result<SolicitudInstanciaDto>>
{
    public async Task<Result<SolicitudInstanciaDto>> Handle(ResolverSolicitudInstanciaCommand request, CancellationToken cancellationToken)
    {
        var solicitud = await solicitudes.ObtenerAsync(ObjectId.Parse(request.SolicitudId), cancellationToken);
        if (solicitud is null)
        {
            return Errores.RecursoNoEncontrado("Solicitud", request.SolicitudId);
        }

        if (solicitud.Estado != EstadosSolicitudInstancia.Registrada)
        {
            return Errores.EstadoInvalido($"La solicitud está {solicitud.Estado}; solo se resuelve una REGISTRADA.");
        }

        if (request.Aprobar == true)
        {
            var delPaciente = (await documentos.ListarPorPacienteAsync(solicitud.PacienteUuid, null, null, null, cancellationToken))
                .Where(d => !d.EsBorrador)
                .Select(d => d.FolioDocumento)
                .ToList();
            var pedidos = request.DocumentosIncluidos is { Count: > 0 } lista ? lista.Distinct().ToList() : delPaciente;
            var ajenos = pedidos.Except(delPaciente).ToList();
            if (ajenos.Count > 0)
            {
                return Errores.DatoInvalido("documentosIncluidos", $"No pertenecen al paciente o son borradores: {string.Join(", ", ajenos)}.");
            }

            solicitud.DocumentosIncluidos = pedidos;
        }

        solicitud.Estado = request.Aprobar == true ? EstadosSolicitudInstancia.Aprobada : EstadosSolicitudInstancia.Rechazada;
        solicitud.MotivoResolucion = request.Motivo?.Trim();
        solicitud.ResueltaPorPersonalUuid = usuario.PersonalUuid;
        await solicitudes.ReemplazarAsync(solicitud, cancellationToken);

        return Result<SolicitudInstanciaDto>.Exito(MapeoSolicitudInstancia.ADto(solicitud, reloj));
    }
}

/// <summary>Genera la copia en PDF con folio (antiguo CU-29) y registra la entrega.</summary>
public sealed record GenerarCopiaCommand(string SolicitudId)
    : IRequest<Result<SolicitudInstanciaDto>>, IRequiereAutorizacion
{
    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.SolicitudAtender];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => [];
}

public sealed class GenerarCopiaValidator : AbstractValidator<GenerarCopiaCommand>
{
    public GenerarCopiaValidator() =>
        RuleFor(c => c.SolicitudId).Must(MapeoSolicitudInstancia.EsIdValido).WithMessage("Id de solicitud inválido.");
}

public sealed class GenerarCopiaHandler(
    ISolicitudesInstanciaRepositorio solicitudes,
    IPacientesRepositorio pacientes,
    IDocumentosRepositorio documentos,
    IGeneradorPdf generadorPdf,
    IAlmacenArchivos almacen,
    IGeneradorFolios folios,
    IUsuarioActual usuario,
    IReloj reloj)
    : IRequestHandler<GenerarCopiaCommand, Result<SolicitudInstanciaDto>>
{
    public async Task<Result<SolicitudInstanciaDto>> Handle(GenerarCopiaCommand request, CancellationToken cancellationToken)
    {
        var solicitud = await solicitudes.ObtenerAsync(ObjectId.Parse(request.SolicitudId), cancellationToken);
        if (solicitud is null)
        {
            return Errores.RecursoNoEncontrado("Solicitud", request.SolicitudId);
        }

        if (solicitud.Estado != EstadosSolicitudInstancia.Aprobada)
        {
            return Errores.EstadoInvalido($"La solicitud está {solicitud.Estado}; la copia se genera de una APROBADA.");
        }

        var paciente = await pacientes.ObtenerPorUuidAsync(solicitud.PacienteUuid, cancellationToken);
        var incluidos = new List<Documento>();
        foreach (var folio in solicitud.DocumentosIncluidos)
        {
            if (await documentos.ObtenerPorFolioAsync(folio, cancellationToken) is { } documento)
            {
                incluidos.Add(documento);
            }
        }

        var ahora = reloj.AhoraUtc;
        var folioCopia = await folios.SiguienteAsync(Folios.SerieCopia, cancellationToken);
        var pdf = generadorPdf.GenerarCopia(new CopiaExpediente(
            folioCopia, reloj.ALocal(ahora), solicitud, paciente!, incluidos.OrderBy(d => d.FechaOrden).ToList()));
        var archivoId = await almacen.GuardarAsync($"{folioCopia}.pdf", TiposMimePermitidos.Pdf, pdf, cancellationToken);

        solicitud.Entrega = new EntregaCopia
        {
            Fecha = ahora,
            FolioCopia = folioCopia,
            ArchivoGridFsId = archivoId,
            EntregadoPorPersonalUuid = usuario.PersonalUuid ?? string.Empty
        };
        solicitud.Estado = EstadosSolicitudInstancia.Entregada;
        await solicitudes.ReemplazarAsync(solicitud, cancellationToken);

        return Result<SolicitudInstanciaDto>.Creado(MapeoSolicitudInstancia.ADto(solicitud, reloj));
    }
}

/// <summary>Descarga el PDF de la copia entregada.</summary>
public sealed record DescargarCopiaQuery(string SolicitudId)
    : IRequest<Result<ArchivoDescargable>>, IRequiereAutorizacion
{
    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.SolicitudAtender];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => [];
}

public sealed class DescargarCopiaValidator : AbstractValidator<DescargarCopiaQuery>
{
    public DescargarCopiaValidator() =>
        RuleFor(c => c.SolicitudId).Must(MapeoSolicitudInstancia.EsIdValido).WithMessage("Id de solicitud inválido.");
}

public sealed class DescargarCopiaHandler(ISolicitudesInstanciaRepositorio solicitudes, IAlmacenArchivos almacen)
    : IRequestHandler<DescargarCopiaQuery, Result<ArchivoDescargable>>
{
    public async Task<Result<ArchivoDescargable>> Handle(DescargarCopiaQuery request, CancellationToken cancellationToken)
    {
        var solicitud = await solicitudes.ObtenerAsync(ObjectId.Parse(request.SolicitudId), cancellationToken);
        if (solicitud is null)
        {
            return Errores.RecursoNoEncontrado("Solicitud", request.SolicitudId);
        }

        var bytes = solicitud.Entrega is null ? null : await almacen.DescargarAsync(solicitud.Entrega.ArchivoGridFsId, cancellationToken);
        return bytes is null
            ? Errores.ArchivoNoEncontrado(solicitud.FolioSolicitud)
            : Result<ArchivoDescargable>.Exito(new ArchivoDescargable($"{solicitud.Entrega!.FolioCopia}.pdf", TiposMimePermitidos.Pdf, bytes));
    }
}
