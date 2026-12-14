using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using TAIH_ExpedienteClinico.Application.Features.Gestion;
using TAIH_ExpedienteClinico.Domain.Catalogos;
using TAIH_ExpedienteClinico.Infrastructure.Persistencia;

namespace TAIH_ExpedienteClinico.Infrastructure.Servicios;

/// <summary>
/// Al arrancar: crea índices, carga el catálogo CIE-10 y (en desarrollo) los datos de ejemplo. Todo es idempotente,
/// así que si el replica set cambia de primario a media inicialización (elección, nodo recuperándose) se reintenta
/// en lugar de tumbar la API.
/// </summary>
public sealed class InicializacionMongoHostedService(
    IServiceProvider servicios,
    ILogger<InicializacionMongoHostedService> logger) : IHostedService
{
    public const int Intentos = 6;

    /// <summary>Espera entre intentos; una elección del replica set tarda de 10 a 30 segundos.</summary>
    public TimeSpan Espera { get; init; } = TimeSpan.FromSeconds(5);

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        for (var intento = 1; ; intento++)
        {
            try
            {
                using var alcance = servicios.CreateScope();
                await alcance.ServiceProvider.GetRequiredService<InicializadorMongo>().InicializarAsync(cancellationToken);
                return;
            }
            catch (Exception error) when (intento < Intentos && EsTransitorio(error))
            {
                logger.LogWarning("MongoDB no está listo ({Error}); reintento {Intento} de {Total} en {Espera} s.",
                    error.Message, intento + 1, Intentos, Espera.TotalSeconds);
                await Task.Delay(Espera, cancellationToken);
            }
        }
    }

    /// <summary>Errores de disponibilidad (sin primario, elección en curso, operación interrumpida o tiempo agotado).</summary>
    public static bool EsTransitorio(Exception error) =>
        error is TimeoutException or MongoDB.Driver.MongoConnectionException or MongoDB.Driver.MongoNotPrimaryException
            or MongoDB.Driver.MongoNodeIsRecoveringException or MongoDB.Driver.MongoWriteConcernException
            or MongoDB.Driver.MongoExecutionTimeoutException;

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>CU-23. Respaldo AUTOMATICO cada <c>Respaldos:IntervaloHoras</c> horas (0 = desactivado).</summary>
public sealed class RespaldoProgramadoService(
    IServiceProvider servicios,
    IOptions<RespaldosOpciones> opciones,
    ILogger<RespaldoProgramadoService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var horas = opciones.Value.IntervaloHoras;
        if (horas <= 0)
        {
            logger.LogInformation("Respaldos automáticos desactivados (Respaldos:IntervaloHoras = 0).");
            return;
        }

        using var temporizador = new PeriodicTimer(TimeSpan.FromHours(horas));
        while (await temporizador.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var alcance = servicios.CreateScope();
                await alcance.ServiceProvider.GetRequiredService<RegistradorRespaldos>().GenerarAsync(TiposRespaldo.Automatico, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogCritical(ex, "ALERTA ADMINISTRADOR: el respaldo automático falló.");
            }
        }
    }
}

/// <summary>Salud de la base: responde <c>ping</c> el primario.</summary>
public sealed class MongoHealthCheck(MongoContexto contexto) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            await contexto.Escritura.RunCommandAsync<BsonDocument>(new BsonDocument("ping", 1), cancellationToken: cancellationToken);
            return HealthCheckResult.Healthy("MongoDB responde.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("MongoDB no responde.", ex);
        }
    }
}
