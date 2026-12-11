using System.Security.Cryptography;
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
using TAIH_ExpedienteClinico.Application.Features.Pacientes;
using TAIH_ExpedienteClinico.Domain.Catalogos;
using TAIH_ExpedienteClinico.Domain.Entidades;
using TAIH_ExpedienteClinico.Domain.Reglas;

namespace TAIH_ExpedienteClinico.Application.Features.Documentos;

/// <summary>
/// EXP-6 / CU-12, CU-35, CU-39. Resultados de Imagenología/laboratorio y notas de Trabajo Social (completos),
/// y documentos externos digitalizados capturados por usuarios de Expediente. Se guardan como REGISTRADO.
/// </summary>
public sealed record RegistrarDocumentoAdjuntoCommand
    : IRequest<Result<DocumentoRegistradoDto>>, IRequiereAutorizacion, IPeticionConModuloOrigen
{
    public string? ModuloOrigen { get; init; }
    public string? FolioReferencia { get; init; }
    public string? PacienteUuid { get; init; }
    public string? TipoDocumento { get; init; }
    public string? AutorPersonalUuid { get; init; }
    public string? FechaDocumento { get; init; }
    public string? Titulo { get; init; }
    public string? FolioOrden { get; init; }
    /// <summary>Texto u objeto; se guarda tal como llega (CLAUDE.md 13.4).</summary>
    public JsonElement? ReferenciaImagenes { get; init; }
    public JsonElement? Contenido { get; init; }
    public ArchivoEntrada? Archivo { get; init; }

    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.AdjuntoRegistrar];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => Modulos.QueAdjuntan;
}

/// <summary>Archivo enviado en EXP-6: <c>{ nombre, tipoMime, contenidoBase64 }</c>.</summary>
public sealed record ArchivoEntrada(string? Nombre, string? TipoMime, string? ContenidoBase64);

public sealed class RegistrarDocumentoAdjuntoValidator : AbstractValidator<RegistrarDocumentoAdjuntoCommand>
{
    public const int LongitudMaximaTitulo = 200;
    public const int LongitudMaximaReferencia = 2000;

    public RegistrarDocumentoAdjuntoValidator(
        IUsuarioActual usuario, IOptions<ContenidoOpciones> contenido, IOptions<ArchivosOpciones> archivos)
    {
        When(_ => usuario.EsServicio(), () =>
        {
            RuleFor(c => c.ModuloOrigen).NotEmpty();
            RuleFor(c => c.FolioReferencia).EsFolioReferenciaDe(c => c.ModuloOrigen);
            RuleFor(c => c.AutorPersonalUuid).EsUuidValido();
        });

        RuleFor(c => c.PacienteUuid).EsUuidValido();
        RuleFor(c => c.TipoDocumento)
            .Must(tipo => tipo is not null && ReglasDocumentos
                .TiposAdjuntoPermitidos(usuario.EsServicio() ? usuario.ModuloServicio() ?? string.Empty : Modulos.Expediente)
                .Contains(tipo))
            .WithMessage(_ => $"Tipos permitidos para el módulo: {string.Join(", ", ReglasDocumentos.TiposAdjuntoPermitidos(usuario.EsServicio() ? usuario.ModuloServicio() ?? string.Empty : Modulos.Expediente))}.")
            .WithErrorCode("TIPO_DOCUMENTO_NO_PERMITIDO");
        RuleFor(c => c.FechaDocumento).EsFechaValida();
        RuleFor(c => c.Titulo).MaximumLength(LongitudMaximaTitulo);
        RuleFor(c => c.FolioOrden).MaximumLength(Formatos.LongitudMaximaFolio);
        RuleFor(c => c.ReferenciaImagenes)
            .Must(r => r is null || r.Value.ValueKind is JsonValueKind.Null or JsonValueKind.String or JsonValueKind.Object)
            .WithMessage("Debe ser texto u objeto.")
            .WithErrorCode("REFERENCIA_IMAGENES_INVALIDA")
            .Must(r => r is null || r.Value.GetRawText().Length <= LongitudMaximaReferencia)
            .WithMessage($"No debe exceder {LongitudMaximaReferencia} caracteres.")
            .WithErrorCode("REFERENCIA_IMAGENES_INVALIDA");

        // 13.4: Imagenología solo manda resultados ya informados; una corrección es otro documento con otro folioReferencia.
        RuleFor(c => c.Contenido)
            .Must(ReglasImagenologia.EstaInformado)
            .When(c => c.TipoDocumento == TiposDocumento.ResultadoImagenologia && c.ModuloOrigen == Modulos.Imagenologia)
            .WithMessage($"Un resultado de Imagenología solo se acepta con contenido.estado = {ReglasImagenologia.EstadoInformado}.")
            .WithErrorCode("RESULTADO_NO_INFORMADO");

        RuleFor(c => c.Contenido).Custom((valor, contexto) =>
        {
            foreach (var falla in ValidadorContenido.Validar(valor, contenido.Value.TamanoMaximoKB))
            {
                contexto.AddFailure(new FluentValidation.Results.ValidationFailure(falla.Campo, falla.Mensaje) { ErrorCode = falla.Codigo });
            }
        });

        When(c => c.Archivo is not null, () =>
        {
            RuleFor(c => c.Archivo!.Nombre).NotEmpty().MaximumLength(LongitudMaximaTitulo).OverridePropertyName("archivo.nombre");
            RuleFor(c => c.Archivo!).Custom((archivo, contexto) =>
            {
                var falla = ValidadorArchivo.Validar(archivo.TipoMime, archivo.ContenidoBase64, archivos.Value.TamanoMaximoMB);
                if (falla is not null)
                {
                    contexto.AddFailure(new FluentValidation.Results.ValidationFailure("archivo", falla) { ErrorCode = "ARCHIVO_NO_PERMITIDO" });
                }
            });
        });
    }
}

/// <summary>
/// Regla de 13.4: si el resultado trae <c>contenido.estado</c>, debe ser <c>INFORMADA</c>. Si no trae estado se acepta:
/// el contrato de EXP-6 no lo exige.
/// </summary>
public static class ReglasImagenologia
{
    public const string EstadoInformado = "INFORMADA";

    public static bool EstaInformado(JsonElement? contenido) =>
        contenido is not { ValueKind: JsonValueKind.Object } objeto
        || !objeto.TryGetProperty("estado", out var estado)
        || estado.ValueKind != JsonValueKind.String
        || estado.GetString() == EstadoInformado;
}

/// <summary>CU-12 flujo 2a: tipo y tamaño permitidos; además el contenido debe corresponder al tipo declarado.</summary>
public static class ValidadorArchivo
{
    public static string? Validar(string? tipoMime, string? contenidoBase64, int tamanoMaximoMb)
    {
        if (tipoMime is null || !TiposMimePermitidos.Todos.Contains(tipoMime))
        {
            return $"Tipo no permitido. Permitidos: {string.Join(", ", TiposMimePermitidos.Todos)}.";
        }

        var bytes = Decodificar(contenidoBase64);
        if (bytes is null || bytes.Length == 0)
        {
            return "contenidoBase64 no es Base64 válido o está vacío.";
        }

        if (bytes.Length > tamanoMaximoMb * 1024L * 1024L)
        {
            return $"El archivo excede el tamaño máximo de {tamanoMaximoMb} MB.";
        }

        return CoincideFirma(tipoMime, bytes) ? null : $"El contenido no corresponde a {tipoMime}.";
    }

    public static byte[]? Decodificar(string? base64)
    {
        if (string.IsNullOrEmpty(base64))
        {
            return null;
        }

        var buffer = new byte[base64.Length];
        return Convert.TryFromBase64String(base64, buffer, out var escritos) ? buffer[..escritos] : null;
    }

    private static bool CoincideFirma(string tipoMime, byte[] bytes) => tipoMime switch
    {
        TiposMimePermitidos.Pdf => bytes.AsSpan().StartsWith("%PDF"u8),
        TiposMimePermitidos.Png => bytes.AsSpan().StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47 }),
        _ => bytes.AsSpan().StartsWith(new byte[] { 0xFF, 0xD8, 0xFF })
    };
}

public sealed class RegistrarDocumentoAdjuntoHandler(
    IPacientesRepositorio pacientes,
    IDocumentosRepositorio documentos,
    IEfectosDocumento efectos,
    IAlmacenArchivos almacen,
    IGeneradorFolios folios,
    IUnidadDeTrabajo unidadDeTrabajo,
    IUsuarioActual usuario,
    IReloj reloj)
    : IRequestHandler<RegistrarDocumentoAdjuntoCommand, Result<DocumentoRegistradoDto>>
{
    public async Task<Result<DocumentoRegistradoDto>> Handle(RegistrarDocumentoAdjuntoCommand request, CancellationToken cancellationToken)
    {
        var esServicio = usuario.EsServicio();
        if (!esServicio && string.IsNullOrEmpty(usuario.PersonalUuid))
        {
            return Errores.SinPermiso("El token de usuario no trae personalUuid.");
        }

        var paciente = await pacientes.ObtenerPorUuidAsync(request.PacienteUuid!, cancellationToken);
        if (paciente is null)
        {
            return Errores.PacienteNoEncontrado(request.PacienteUuid!);
        }

        if (esServicio && await documentos.ObtenerPorOrigenAsync(request.ModuloOrigen!, request.FolioReferencia!, cancellationToken) is { } previo)
        {
            return Result<DocumentoRegistradoDto>.Exito(new(previo.FolioDocumento, previo.Estado));
        }

        var restriccion = ErroresExpediente.PorRestriccion(paciente);
        if (restriccion is not null)
        {
            return restriccion;
        }

        var ahora = reloj.AhoraUtc;
        var documento = new Documento
        {
            FolioDocumento = await folios.SiguienteAsync(Folios.SerieDocumento, cancellationToken),
            PacienteUuid = paciente.PacienteUuid,
            Categoria = CategoriasDocumento.Adjunto,
            TipoDocumento = request.TipoDocumento!,
            ModuloOrigen = esServicio ? request.ModuloOrigen! : Modulos.Expediente,
            FolioReferencia = esServicio ? request.FolioReferencia! : FoliosInterfaz.Nuevo(),
            AutorPersonalUuid = esServicio ? request.AutorPersonalUuid! : usuario.PersonalUuid!,
            FechaDocumento = request.FechaDocumento,
            Titulo = request.Titulo,
            FolioOrden = request.FolioOrden,
            ReferenciaImagenes = ConversorJson.ABsonValor(request.ReferenciaImagenes),
            Contenido = ConversorJson.ABson(request.Contenido!.Value),
            Estado = EstadosDocumento.Registrado,
            CreadoEn = ahora
        };

        // CLAUDE.md 5.3 paso 7: el binario va a GridFS antes del insert; si el insert falla, se borra.
        if (request.Archivo is { } archivo)
        {
            var bytes = ValidadorArchivo.Decodificar(archivo.ContenidoBase64)!;
            documento.Archivo = new ArchivoDocumento
            {
                Nombre = archivo.Nombre!,
                TipoMime = archivo.TipoMime!,
                TamanoBytes = bytes.LongLength,
                Sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)),
                GridFsId = await almacen.GuardarAsync(archivo.Nombre!, archivo.TipoMime!, bytes, cancellationToken)
            };
        }

        try
        {
            await unidadDeTrabajo.EjecutarAsync(async ct =>
            {
                await documentos.InsertarAsync(documento, ct);
                await efectos.AplicarAsync(documento, ct);
                await pacientes.RegistrarActividadAsync(paciente.PacienteUuid, ahora, ct);
            }, cancellationToken);
        }
        catch (Exception excepcion)
        {
            if (documento.Archivo is not null)
            {
                await almacen.EliminarAsync(documento.Archivo.GridFsId, CancellationToken.None);
            }

            if (excepcion is RegistroDuplicadoException && esServicio
                && await documentos.ObtenerPorOrigenAsync(request.ModuloOrigen!, request.FolioReferencia!, cancellationToken) is { } existente)
            {
                return Result<DocumentoRegistradoDto>.Exito(new(existente.FolioDocumento, existente.Estado));
            }

            throw;
        }

        return Result<DocumentoRegistradoDto>.Creado(new(documento.FolioDocumento, documento.Estado));
    }
}
