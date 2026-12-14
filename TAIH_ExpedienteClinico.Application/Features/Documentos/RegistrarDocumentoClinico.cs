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
/// EXP-5 / CU-07 a CU-11. Con token de servicio (CE, URG, HOS, QX) se guarda FIRMADO y es idempotente.
/// Con token de usuario se guarda como BORRADOR del propio usuario (moduloOrigen=EXP) hasta firmarlo (CU-25).
/// </summary>
public sealed record RegistrarDocumentoClinicoCommand
    : IRequest<Result<DocumentoRegistradoDto>>, IRequiereAutorizacion, IPeticionConModuloOrigen
{
    public string? ModuloOrigen { get; init; }
    public string? FolioReferencia { get; init; }
    public string? PacienteUuid { get; init; }
    public string? TipoDocumento { get; init; }
    public string? TipoNota { get; init; }
    public string? AutorPersonalUuid { get; init; }
    public string? FechaHora { get; init; }
    public JsonElement? Contenido { get; init; }

    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => PermisosDocumento.ParaEscribir(TipoDocumento);
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => ReglasDocumentos.ModulosClinicos;
}

public sealed class RegistrarDocumentoClinicoValidator : AbstractValidator<RegistrarDocumentoClinicoCommand>
{
    public RegistrarDocumentoClinicoValidator(IUsuarioActual usuario, IOptions<ContenidoOpciones> opciones)
    {
        When(_ => usuario.EsServicio(), () =>
        {
            RuleFor(c => c.ModuloOrigen).NotEmpty();
            RuleFor(c => c.FolioReferencia).EsFolioReferenciaDe(c => c.ModuloOrigen);
            RuleFor(c => c.AutorPersonalUuid).EsUuidValido();
            RuleFor(c => c.FechaHora).EsFechaHoraLocalValida();
        });

        RuleFor(c => c.FechaHora).EsFechaHoraLocalValida().When(c => !usuario.EsServicio() && c.FechaHora is not null);
        RuleFor(c => c.PacienteUuid).EsUuidValido();
        RuleFor(c => c.TipoDocumento).EnCatalogo(TiposDocumento.ClinicosRecibibles);
        RuleFor(c => c.TipoNota)
            .Must((c, nota) => ReglasTipoNota.EsValido(c.TipoDocumento, nota))
            .WithMessage(ReglasTipoNota.Mensaje)
            .WithErrorCode("TIPO_NOTA_INVALIDO");

        RuleFor(c => c.Contenido).Custom((contenido, contexto) =>
        {
            foreach (var falla in ValidadorContenido.Validar(contenido, opciones.Value.TamanoMaximoKB))
            {
                contexto.AddFailure(new FluentValidation.Results.ValidationFailure(falla.Campo, falla.Mensaje) { ErrorCode = falla.Codigo });
            }
        });
    }
}

/// <summary>tipoNota es obligatorio con NOTA_MEDICA y debe ser null con cualquier otro tipo.</summary>
public static class ReglasTipoNota
{
    public static bool EsValido(string? tipoDocumento, string? tipoNota) =>
        tipoDocumento == TiposDocumento.NotaMedica
            ? tipoNota is not null && TiposNota.Todos.Contains(tipoNota)
            : tipoNota is null;

    public static readonly string Mensaje =
        $"Con NOTA_MEDICA es obligatorio ({string.Join(", ", TiposNota.Todos)}); con otro tipo debe ser null.";
}

public sealed class RegistrarDocumentoClinicoHandler(
    IPacientesRepositorio pacientes,
    IDocumentosRepositorio documentos,
    IEfectosDocumento efectos,
    IGeneradorFolios folios,
    IUnidadDeTrabajo unidadDeTrabajo,
    IUsuarioActual usuario,
    IReloj reloj)
    : IRequestHandler<RegistrarDocumentoClinicoCommand, Result<DocumentoRegistradoDto>>
{
    public async Task<Result<DocumentoRegistradoDto>> Handle(RegistrarDocumentoClinicoCommand request, CancellationToken cancellationToken)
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
        var autor = esServicio ? request.AutorPersonalUuid! : usuario.PersonalUuid!;
        var documento = new Documento
        {
            FolioDocumento = await folios.SiguienteAsync(Folios.SerieDocumento, cancellationToken),
            PacienteUuid = paciente.PacienteUuid,
            Categoria = CategoriasDocumento.Clinico,
            TipoDocumento = request.TipoDocumento!,
            TipoNota = request.TipoNota,
            ModuloOrigen = esServicio ? request.ModuloOrigen! : Modulos.Expediente,
            FolioReferencia = esServicio ? request.FolioReferencia! : FoliosInterfaz.Nuevo(),
            AutorPersonalUuid = autor,
            FechaHora = request.FechaHora ?? reloj.ALocal(ahora),
            Contenido = ConversorJson.ABson(request.Contenido!.Value),
            Estado = esServicio ? EstadosDocumento.Firmado : EstadosDocumento.Borrador,
            FirmadoEn = esServicio ? ahora : null,
            FirmadoPorPersonalUuid = esServicio ? autor : null,
            CreadoEn = ahora
        };

        try
        {
            await unidadDeTrabajo.EjecutarAsync(async ct =>
            {
                await documentos.InsertarAsync(documento, ct);
                if (!documento.EsBorrador)
                {
                    await efectos.AplicarAsync(documento, ct);
                }

                await pacientes.RegistrarActividadAsync(paciente.PacienteUuid, ahora, ct);
            }, cancellationToken);
        }
        catch (RegistroDuplicadoException) when (esServicio)
        {
            var existente = await documentos.ObtenerPorOrigenAsync(request.ModuloOrigen!, request.FolioReferencia!, cancellationToken);
            if (existente is null)
            {
                throw;
            }

            return Result<DocumentoRegistradoDto>.Exito(new(existente.FolioDocumento, existente.Estado));
        }

        return Result<DocumentoRegistradoDto>.Creado(new(documento.FolioDocumento, documento.Estado));
    }
}

/// <summary>Traduce la restricción de escritura del expediente a su error (reglas 5 y 6).</summary>
public static class ErroresExpediente
{
    public static Error? PorRestriccion(Paciente paciente) => paciente.RestriccionParaDocumentos() switch
    {
        RestriccionEscritura.PacienteFallecido => Errores.PacienteFallecido(paciente.PacienteUuid),
        RestriccionEscritura.ExpedienteNoEditable => Errores.ExpedienteNoEditable(paciente.EstadoExpediente),
        _ => null
    };

    /// <summary>Solo verifica que el expediente sea editable (para addendum, que sí se permite en fallecidos).</summary>
    public static Error? SiNoEditable(Paciente paciente) =>
        paciente.EsEditable ? null : Errores.ExpedienteNoEditable(paciente.EstadoExpediente);
}
