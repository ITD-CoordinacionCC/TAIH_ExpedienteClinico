using System.Text.Json.Serialization;
using FluentValidation;
using MediatR;
using MongoDB.Bson;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;
using TAIH_ExpedienteClinico.Application.Comun.Resultados;
using TAIH_ExpedienteClinico.Application.Comun.Seguridad;
using TAIH_ExpedienteClinico.Application.Comun.Validacion;
using TAIH_ExpedienteClinico.Application.Features.Documentos;
using TAIH_ExpedienteClinico.Application.Features.Pacientes;
using TAIH_ExpedienteClinico.Domain.Catalogos;
using TAIH_ExpedienteClinico.Domain.Entidades;
using TAIH_ExpedienteClinico.Domain.Reglas;

namespace TAIH_ExpedienteClinico.Application.Features.Fallecimientos;

/// <summary>
/// EXP-8 / CU-40 (CLAUDE.md 13.6 y 15.3). Lo registra:
/// <list type="bullet">
/// <item>un usuario de Expediente (<c>EXP_MEDICO</c> o <c>EXP_REGISTRO</c>): <c>moduloOrigen=EXP</c> y el folio lo genera el servidor;</item>
/// <item>o un módulo con token de servicio (<c>URG</c>, <c>HOS</c>, <c>QX</c>; hoy solo Urgencias): con <c>moduloOrigen</c>,
/// <c>folioReferencia</c> y <c>medicoCertificaPersonalUuid</c>, idempotente por <c>moduloOrigen + folioReferencia</c>.</item>
/// </list>
/// Guarda el documento FALLECIMIENTO firmado y marca al paciente como fallecido; el estado del expediente no cambia.
/// Una incidencia <c>EVENTO_CENTINELA</c> nunca marca fallecido. Corrección: addendum (CU-26).
/// </summary>
public sealed record RegistrarFallecimientoCommand
    : IRequest<Result<FallecimientoRegistradoDto>>, IRequiereAutorizacion, IPeticionConModuloOrigen
{
    public string? ModuloOrigen { get; init; }
    public string? FolioReferencia { get; init; }
    public string? PacienteUuid { get; init; }
    public string? FechaHoraFallecimiento { get; init; }
    public string? CausaCie10 { get; init; }

    /// <summary>Médico que certifica. Obligatorio con token de servicio; con token de usuario, por defecto el usuario.</summary>
    public string? MedicoCertificaPersonalUuid { get; init; }

    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.FallecimientoRegistrar];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => Modulos.QueRegistranFallecimiento;
}

public sealed record FallecimientoRegistradoDto(string FolioDocumento, string EstadoExpediente, bool Fallecido);

public sealed class RegistrarFallecimientoValidator : AbstractValidator<RegistrarFallecimientoCommand>
{
    public const int LongitudMaximaCodigo = 10;

    public RegistrarFallecimientoValidator(IUsuarioActual usuario, IReloj reloj)
    {
        When(_ => usuario.EsServicio(), () =>
        {
            RuleFor(c => c.ModuloOrigen).NotEmpty();
            RuleFor(c => c.FolioReferencia).EsFolioReferenciaDe(c => c.ModuloOrigen);
            RuleFor(c => c.MedicoCertificaPersonalUuid).EsUuidValido();
        });

        RuleFor(c => c.PacienteUuid).EsUuidValido();
        RuleFor(c => c.MedicoCertificaPersonalUuid).EsUuidValido()
            .When(c => !usuario.EsServicio() && c.MedicoCertificaPersonalUuid is not null);
        RuleFor(c => c.FechaHoraFallecimiento).EsFechaHoraLocalValida();
        RuleFor(c => c.FechaHoraFallecimiento)
            .Must(f => Formatos.AFechaHora(f!) <= Formatos.AFechaHora(reloj.ALocal(reloj.AhoraUtc)))
            .When(c => Formatos.EsFechaHoraLocal(c.FechaHoraFallecimiento))
            .WithMessage("No puede ser una fecha futura.")
            .WithErrorCode("FECHA_INVALIDA");
        RuleFor(c => c.CausaCie10).NotEmpty().MaximumLength(LongitudMaximaCodigo);
    }
}

public sealed class RegistrarFallecimientoHandler(
    IPacientesRepositorio pacientes,
    IDocumentosRepositorio documentos,
    ICatalogoCie10Lectura catalogo,
    IGeneradorFolios folios,
    IUnidadDeTrabajo unidadDeTrabajo,
    IUsuarioActual usuario,
    IReloj reloj)
    : IRequestHandler<RegistrarFallecimientoCommand, Result<FallecimientoRegistradoDto>>
{
    public async Task<Result<FallecimientoRegistradoDto>> Handle(RegistrarFallecimientoCommand request, CancellationToken cancellationToken)
    {
        var esServicio = usuario.EsServicio();
        var paciente = await pacientes.ObtenerPorUuidAsync(request.PacienteUuid!, cancellationToken);
        if (paciente is null)
        {
            return Errores.PacienteNoEncontrado(request.PacienteUuid!);
        }

        // Reintento del mismo módulo: 200 con la misma respuesta (se consulta en el primario).
        if (esServicio && await documentos.ObtenerPorOrigenAsync(request.ModuloOrigen!, request.FolioReferencia!, cancellationToken) is { } previo)
        {
            return Result<FallecimientoRegistradoDto>.Exito(new(previo.FolioDocumento, paciente.EstadoExpediente, true));
        }

        // Ya fallecido → 409 PACIENTE_FALLECIDO; bloqueado o en depuración → 409 EXPEDIENTE_NO_EDITABLE.
        var restriccion = ErroresExpediente.PorRestriccion(paciente);
        if (restriccion is not null)
        {
            return restriccion;
        }

        var medico = request.MedicoCertificaPersonalUuid ?? usuario.PersonalUuid;
        if (string.IsNullOrEmpty(medico))
        {
            return Errores.DatoInvalido("medicoCertificaPersonalUuid", "Es obligatorio.");
        }

        var causa = request.CausaCie10!.Trim().ToUpperInvariant();
        var enCatalogo = await catalogo.ObtenerAsync(causa, cancellationToken);
        var ahora = reloj.AhoraUtc;

        var documento = new Documento
        {
            FolioDocumento = await folios.SiguienteAsync(Folios.SerieDocumento, cancellationToken),
            PacienteUuid = paciente.PacienteUuid,
            Categoria = CategoriasDocumento.Clinico,
            TipoDocumento = TiposDocumento.Fallecimiento,
            ModuloOrigen = esServicio ? request.ModuloOrigen! : Modulos.Expediente,
            FolioReferencia = esServicio ? request.FolioReferencia! : FoliosInterfaz.Nuevo(),
            AutorPersonalUuid = medico,
            FechaHora = request.FechaHoraFallecimiento,
            Contenido = new BsonDocument
            {
                ["fechaHoraFallecimiento"] = request.FechaHoraFallecimiento,
                ["causaCie10"] = causa,
                ["causaDescripcion"] = enCatalogo?.Descripcion is { } descripcion ? descripcion : BsonNull.Value,
                ["causaEnCatalogo"] = enCatalogo is not null,
                ["medicoCertificaPersonalUuid"] = medico,
                ["registradoPorPersonalUuid"] = usuario.PersonalUuid is { } registro ? registro : BsonNull.Value
            },
            Estado = EstadosDocumento.Firmado,
            FirmadoEn = ahora,
            FirmadoPorPersonalUuid = medico,
            CreadoEn = ahora
        };

        try
        {
            await unidadDeTrabajo.EjecutarAsync(async ct =>
            {
                await documentos.InsertarAsync(documento, ct);
                await pacientes.MarcarFallecidoAsync(paciente.PacienteUuid, request.FechaHoraFallecimiento!, ahora, ct);
            }, cancellationToken);
        }
        catch (RegistroDuplicadoException) when (esServicio)
        {
            // Carrera entre dos reintentos iguales: gana el primero y el segundo recibe su respuesta.
            var existente = await documentos.ObtenerPorOrigenAsync(request.ModuloOrigen!, request.FolioReferencia!, cancellationToken);
            if (existente is null)
            {
                throw;
            }

            return Result<FallecimientoRegistradoDto>.Exito(new(existente.FolioDocumento, paciente.EstadoExpediente, true));
        }

        return Result<FallecimientoRegistradoDto>.Creado(new(documento.FolioDocumento, paciente.EstadoExpediente, true));
    }
}
