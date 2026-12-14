using System.Text.Json;
using System.Text.Json.Serialization;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Options;
using TAIH_ExpedienteClinico.Application.Comun;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;
using TAIH_ExpedienteClinico.Application.Comun.Resultados;
using TAIH_ExpedienteClinico.Application.Comun.Seguridad;
using TAIH_ExpedienteClinico.Application.Comun.Validacion;

namespace TAIH_ExpedienteClinico.Application.Features.Documentos;

/// <summary>Edita un BORRADOR propio (CU-07 a CU-11). Un documento firmado ya no se edita: se corrige con addendum.</summary>
public sealed record ActualizarBorradorCommand
    : IRequest<Result<DocumentoRegistradoDto>>, IRequiereAutorizacion
{
    [JsonIgnore] public string FolioDocumento { get; init; } = string.Empty;

    public string? TipoNota { get; init; }
    public string? FechaHora { get; init; }
    public JsonElement? Contenido { get; init; }

    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => PermisosDocumento.Escritura;
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => [];
}

public sealed class ActualizarBorradorValidator : AbstractValidator<ActualizarBorradorCommand>
{
    public ActualizarBorradorValidator(IOptions<ContenidoOpciones> opciones)
    {
        RuleFor(c => c.FolioDocumento).NotEmpty().MaximumLength(Formatos.LongitudMaximaFolio);
        RuleFor(c => c.FechaHora).EsFechaHoraLocalValida().When(c => c.FechaHora is not null);
        RuleFor(c => c.Contenido).Custom((contenido, contexto) =>
        {
            foreach (var falla in ValidadorContenido.Validar(contenido, opciones.Value.TamanoMaximoKB))
            {
                contexto.AddFailure(new FluentValidation.Results.ValidationFailure(falla.Campo, falla.Mensaje) { ErrorCode = falla.Codigo });
            }
        });
    }
}

public sealed class ActualizarBorradorHandler(
    IDocumentosRepositorio documentos,
    IPacientesRepositorio pacientes,
    IUsuarioActual usuario)
    : IRequestHandler<ActualizarBorradorCommand, Result<DocumentoRegistradoDto>>
{
    public async Task<Result<DocumentoRegistradoDto>> Handle(ActualizarBorradorCommand request, CancellationToken cancellationToken)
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

        if (!documento.EsBorrador)
        {
            return Errores.EstadoInvalido("Solo se edita un BORRADOR; un documento firmado se corrige con addendum.");
        }

        if (!ReglasTipoNota.EsValido(documento.TipoDocumento, request.TipoNota))
        {
            return Errores.DatoInvalido("tipoNota", ReglasTipoNota.Mensaje, "TIPO_NOTA_INVALIDO");
        }

        var paciente = await pacientes.ObtenerPorUuidAsync(documento.PacienteUuid, cancellationToken);
        var restriccion = ErroresExpediente.PorRestriccion(paciente!);
        if (restriccion is not null)
        {
            return restriccion;
        }

        documento.TipoNota = request.TipoNota;
        documento.FechaHora = request.FechaHora ?? documento.FechaHora;
        documento.Contenido = ConversorJson.ABson(request.Contenido!.Value);
        await documentos.ReemplazarAsync(documento, cancellationToken);

        return Result<DocumentoRegistradoDto>.Exito(new(documento.FolioDocumento, documento.Estado));
    }
}

/// <summary>
/// CU-25. Firma y cierra un borrador: solo su autor (el personalUuid del token debe ser el del autor).
/// Al firmar se aplican los efectos (mediciones, diagnósticos) y el documento queda inalterable.
/// </summary>
public sealed record FirmarDocumentoCommand(string FolioDocumento)
    : IRequest<Result<DocumentoDto>>, IRequiereAutorizacion
{
    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.Firmar];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => [];
}

public sealed class FirmarDocumentoValidator : AbstractValidator<FirmarDocumentoCommand>
{
    public FirmarDocumentoValidator() =>
        RuleFor(c => c.FolioDocumento).NotEmpty().MaximumLength(Formatos.LongitudMaximaFolio);
}

public sealed class FirmarDocumentoHandler(
    IDocumentosRepositorio documentos,
    IPacientesRepositorio pacientes,
    IEfectosDocumento efectos,
    IUnidadDeTrabajo unidadDeTrabajo,
    IUsuarioActual usuario,
    IReloj reloj)
    : IRequestHandler<FirmarDocumentoCommand, Result<DocumentoDto>>
{
    public async Task<Result<DocumentoDto>> Handle(FirmarDocumentoCommand request, CancellationToken cancellationToken)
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

        if (!documento.EsBorrador)
        {
            return Errores.EstadoInvalido($"El documento ya está {documento.Estado}.");
        }

        var paciente = await pacientes.ObtenerPorUuidAsync(documento.PacienteUuid, cancellationToken);
        var noEditable = ErroresExpediente.SiNoEditable(paciente!);
        if (noEditable is not null)
        {
            return noEditable;
        }

        var ahora = reloj.AhoraUtc;
        documento.Firmar(usuario.PersonalUuid!, ahora);

        await unidadDeTrabajo.EjecutarAsync(async ct =>
        {
            await documentos.ReemplazarAsync(documento, ct);
            await efectos.AplicarAsync(documento, ct);
            await pacientes.RegistrarActividadAsync(documento.PacienteUuid, ahora, ct);
        }, cancellationToken);

        return Result<DocumentoDto>.Exito(MapeoDocumento.ADto(documento, reloj));
    }
}
