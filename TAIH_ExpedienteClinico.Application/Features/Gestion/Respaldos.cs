using System.Text.Json.Serialization;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;
using MongoDB.Bson;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;
using TAIH_ExpedienteClinico.Application.Comun.Resultados;
using TAIH_ExpedienteClinico.Application.Comun.Seguridad;
using TAIH_ExpedienteClinico.Domain.Catalogos;
using TAIH_ExpedienteClinico.Domain.Entidades;

namespace TAIH_ExpedienteClinico.Application.Features.Gestion;

public sealed record RespaldoDto(
    string Id,
    string Fecha,
    string Tipo,
    string Ruta,
    long TamanoBytes,
    string Sha256,
    string Estado,
    string? DetalleError,
    string? RestauradoEn,
    string? VerificacionIntegridad);

public static class MapeoRespaldo
{
    public static RespaldoDto ADto(Respaldo r, IReloj reloj) => new(
        r.Id.ToString(), reloj.ALocal(r.Fecha), r.Tipo, r.Ruta, r.TamanoBytes, r.Sha256, r.Estado, r.DetalleError,
        r.RestauradoEn is { } restaurado ? reloj.ALocal(restaurado) : null, r.VerificacionIntegridad);
}

/// <summary>
/// CU-23. Genera un respaldo y deja registro OK o FALLIDO. Lo usan el endpoint (MANUAL) y la tarea programada (AUTOMATICO).
/// Una falla se notifica al administrador como log crítico (no se avisa a otros módulos).
/// </summary>
public sealed class RegistradorRespaldos(
    IServicioRespaldos servicio,
    IRespaldosRepositorio respaldos,
    IReloj reloj,
    ILogger<RegistradorRespaldos> logger)
{
    public async Task<Respaldo> GenerarAsync(string tipo, CancellationToken ct)
    {
        var resultado = await servicio.GenerarAsync(ct);
        var respaldo = new Respaldo
        {
            Fecha = reloj.AhoraUtc,
            Tipo = tipo,
            Ruta = resultado.Ruta,
            TamanoBytes = resultado.TamanoBytes,
            Sha256 = resultado.Sha256,
            Estado = resultado.Exito ? EstadosRespaldo.Ok : EstadosRespaldo.Fallido,
            DetalleError = resultado.Error
        };
        await respaldos.InsertarAsync(respaldo, ct);

        if (!resultado.Exito)
        {
            logger.LogCritical("ALERTA ADMINISTRADOR: falló el respaldo {Tipo}: {Error}", tipo, resultado.Error);
        }

        return respaldo;
    }
}

public sealed record GenerarRespaldoCommand
    : IRequest<Result<RespaldoDto>>, IRequiereAutorizacion
{
    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.Respaldar];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => [];
}

public sealed class GenerarRespaldoHandler(RegistradorRespaldos registrador, IReloj reloj)
    : IRequestHandler<GenerarRespaldoCommand, Result<RespaldoDto>>
{
    public async Task<Result<RespaldoDto>> Handle(GenerarRespaldoCommand request, CancellationToken cancellationToken)
    {
        var respaldo = await registrador.GenerarAsync(TiposRespaldo.Manual, cancellationToken);
        return Result<RespaldoDto>.Creado(MapeoRespaldo.ADto(respaldo, reloj));
    }
}

public sealed record ListarRespaldosQuery
    : IRequest<Result<IReadOnlyList<RespaldoDto>>>, IRequiereAutorizacion
{
    public const int Maximo = 100;

    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.Respaldar];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => [];
}

public sealed class ListarRespaldosHandler(IRespaldosLectura respaldos, IReloj reloj)
    : IRequestHandler<ListarRespaldosQuery, Result<IReadOnlyList<RespaldoDto>>>
{
    public async Task<Result<IReadOnlyList<RespaldoDto>>> Handle(ListarRespaldosQuery request, CancellationToken cancellationToken)
    {
        var lista = await respaldos.ListarAsync(ListarRespaldosQuery.Maximo, cancellationToken);
        return Result<IReadOnlyList<RespaldoDto>>.Exito(lista.Select(r => MapeoRespaldo.ADto(r, reloj)).ToList());
    }
}

/// <summary>CU-23. Restaura un respaldo OK elegido por el administrador y verifica integridad (hash y conteos).</summary>
public sealed record RestaurarRespaldoCommand(string RespaldoId)
    : IRequest<Result<RespaldoDto>>, IRequiereAutorizacion
{
    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.Respaldar];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => [];
}

public sealed class RestaurarRespaldoValidator : AbstractValidator<RestaurarRespaldoCommand>
{
    public RestaurarRespaldoValidator() =>
        RuleFor(c => c.RespaldoId).Must(id => ObjectId.TryParse(id, out _)).WithMessage("Id de respaldo inválido.");
}

public sealed class RestaurarRespaldoHandler(
    IRespaldosRepositorio respaldos,
    IServicioRespaldos servicio,
    IReloj reloj,
    ILogger<RestaurarRespaldoHandler> logger)
    : IRequestHandler<RestaurarRespaldoCommand, Result<RespaldoDto>>
{
    public async Task<Result<RespaldoDto>> Handle(RestaurarRespaldoCommand request, CancellationToken cancellationToken)
    {
        var respaldo = await respaldos.ObtenerAsync(ObjectId.Parse(request.RespaldoId), cancellationToken);
        if (respaldo is null)
        {
            return Errores.RecursoNoEncontrado("Respaldo", request.RespaldoId);
        }

        if (respaldo.Estado != EstadosRespaldo.Ok)
        {
            return Errores.EstadoInvalido("Solo se restaura un respaldo en estado OK.");
        }

        var resultado = await servicio.RestaurarAsync(respaldo, cancellationToken);
        respaldo.RestauradoEn = reloj.AhoraUtc;
        respaldo.VerificacionIntegridad = resultado.IntegridadVerificada ? ResultadosVerificacion.Ok : ResultadosVerificacion.Fallida;
        respaldo.DetalleError = resultado.Error;
        await respaldos.ReemplazarAsync(respaldo, cancellationToken);

        if (!resultado.Exito || !resultado.IntegridadVerificada)
        {
            logger.LogCritical("ALERTA ADMINISTRADOR: la restauración del respaldo {Id} no pasó la verificación: {Error}", respaldo.Id, resultado.Error);
        }

        return Result<RespaldoDto>.Exito(MapeoRespaldo.ADto(respaldo, reloj));
    }
}
