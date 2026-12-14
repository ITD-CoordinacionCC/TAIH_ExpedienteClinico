using System.Text.Json.Serialization;
using FluentValidation;
using MediatR;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;
using TAIH_ExpedienteClinico.Application.Comun.Resultados;
using TAIH_ExpedienteClinico.Application.Comun.Seguridad;
using TAIH_ExpedienteClinico.Application.Comun.Validacion;
using TAIH_ExpedienteClinico.Domain.Catalogos;
using TAIH_ExpedienteClinico.Domain.Reglas;

namespace TAIH_ExpedienteClinico.Application.Features.Documentos;

/// <summary>EXP-7 / CU-19. Un documento completo, si quien pregunta puede verlo (6.3); si no, 403.</summary>
public sealed record ObtenerDocumentoQuery(string FolioDocumento)
    : IRequest<Result<DocumentoDto>>, IRequiereAutorizacion
{
    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.DocumentoLeer];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => Modulos.QueConsultanDocumentos;
}

public sealed class ObtenerDocumentoValidator : AbstractValidator<ObtenerDocumentoQuery>
{
    public ObtenerDocumentoValidator() =>
        RuleFor(q => q.FolioDocumento).NotEmpty().MaximumLength(Formatos.LongitudMaximaFolio);
}

public sealed class ObtenerDocumentoHandler(IDocumentosLectura documentos, IUsuarioActual usuario, IReloj reloj)
    : IRequestHandler<ObtenerDocumentoQuery, Result<DocumentoDto>>
{
    public async Task<Result<DocumentoDto>> Handle(ObtenerDocumentoQuery request, CancellationToken cancellationToken)
    {
        var documento = await documentos.ObtenerPorFolioAsync(request.FolioDocumento, cancellationToken);
        if (documento is null)
        {
            return Errores.DocumentoNoEncontrado(request.FolioDocumento);
        }

        return VisibilidadDocumentos.PuedeVer(usuario, documento)
            ? Result<DocumentoDto>.Exito(MapeoDocumento.ADto(documento, reloj))
            : Errores.SinPermiso("No puede consultar este documento.");
    }
}

/// <summary>
/// EXP-9 / CU-19. Documentos completos del paciente, del más reciente al más antiguo, filtrados por visibilidad (6.3).
/// Es la vía para leer resultados completos (p. ej. <c>tipoDocumento=RESULTADO_LABORATORIO</c>).
/// </summary>
public sealed record ListarDocumentosPacienteQuery(string PacienteUuid, string? TipoDocumento, string? Desde)
    : IRequest<Result<IReadOnlyList<DocumentoDto>>>, IRequiereAutorizacion, IPeticionDePaciente
{
    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.DocumentoLeer];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => Modulos.QueConsultanDocumentos;
}

public sealed class ListarDocumentosPacienteValidator : AbstractValidator<ListarDocumentosPacienteQuery>
{
    private static readonly IReadOnlyList<string> TodosLosTipos =
        [.. TiposDocumento.ClinicosRecibibles, TiposDocumento.Fallecimiento, .. TiposDocumento.Adjuntos];

    public ListarDocumentosPacienteValidator()
    {
        RuleFor(q => q.PacienteUuid).EsUuidValido();
        RuleFor(q => q.TipoDocumento).EnCatalogo(TodosLosTipos).When(q => !string.IsNullOrEmpty(q.TipoDocumento));
        RuleFor(q => q.Desde).EsFechaValida().When(q => !string.IsNullOrEmpty(q.Desde));
    }
}

public sealed class ListarDocumentosPacienteHandler(
    IPacientesLectura pacientes,
    IDocumentosLectura documentos,
    IUsuarioActual usuario,
    IReloj reloj)
    : IRequestHandler<ListarDocumentosPacienteQuery, Result<IReadOnlyList<DocumentoDto>>>
{
    public async Task<Result<IReadOnlyList<DocumentoDto>>> Handle(ListarDocumentosPacienteQuery request, CancellationToken cancellationToken)
    {
        if (await pacientes.ObtenerPorUuidAsync(request.PacienteUuid, cancellationToken) is null)
        {
            return Errores.PacienteNoEncontrado(request.PacienteUuid);
        }

        var lista = await documentos.ListarPorPacienteAsync(
            request.PacienteUuid,
            string.IsNullOrEmpty(request.TipoDocumento) ? null : request.TipoDocumento,
            string.IsNullOrEmpty(request.Desde) ? null : request.Desde,
            null,
            cancellationToken);

        var visibles = lista
            .Where(d => VisibilidadDocumentos.PuedeVer(usuario, d))
            .Select(d => MapeoDocumento.ADto(d, reloj))
            .ToList();

        return Result<IReadOnlyList<DocumentoDto>>.Exito(visibles);
    }
}

/// <summary>Descarga el archivo (GridFS) de un adjunto, con la misma visibilidad que EXP-7.</summary>
public sealed record DescargarArchivoDocumentoQuery(string FolioDocumento)
    : IRequest<Result<ArchivoDescargable>>, IRequiereAutorizacion
{
    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.DocumentoLeer, Permisos.AdjuntoRegistrar];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => Modulos.QueConsultanDocumentos;
}

public sealed class DescargarArchivoDocumentoValidator : AbstractValidator<DescargarArchivoDocumentoQuery>
{
    public DescargarArchivoDocumentoValidator() =>
        RuleFor(q => q.FolioDocumento).NotEmpty().MaximumLength(Formatos.LongitudMaximaFolio);
}

public sealed class DescargarArchivoDocumentoHandler(
    IDocumentosLectura documentos,
    IAlmacenArchivos almacen,
    IUsuarioActual usuario)
    : IRequestHandler<DescargarArchivoDocumentoQuery, Result<ArchivoDescargable>>
{
    public async Task<Result<ArchivoDescargable>> Handle(DescargarArchivoDocumentoQuery request, CancellationToken cancellationToken)
    {
        var documento = await documentos.ObtenerPorFolioAsync(request.FolioDocumento, cancellationToken);
        if (documento is null)
        {
            return Errores.DocumentoNoEncontrado(request.FolioDocumento);
        }

        if (!VisibilidadDocumentos.PuedeVer(usuario, documento))
        {
            return Errores.SinPermiso("No puede consultar este documento.");
        }

        var bytes = documento.Archivo is null ? null : await almacen.DescargarAsync(documento.Archivo.GridFsId, cancellationToken);
        return bytes is null
            ? Errores.ArchivoNoEncontrado(request.FolioDocumento)
            : Result<ArchivoDescargable>.Exito(new ArchivoDescargable(documento.Archivo!.Nombre, documento.Archivo.TipoMime, bytes));
    }
}
