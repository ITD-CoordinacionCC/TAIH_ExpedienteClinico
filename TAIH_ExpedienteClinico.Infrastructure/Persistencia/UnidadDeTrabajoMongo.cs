using Microsoft.Extensions.Options;
using MongoDB.Driver;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;

namespace TAIH_ExpedienteClinico.Infrastructure.Persistencia;

/// <summary>Sesión de Mongo vigente durante una transacción (una por petición HTTP).</summary>
public sealed class SesionMongo
{
    public IClientSessionHandle? Actual { get; set; }
}

/// <summary>
/// Ejecuta las escrituras de un Command como una transacción del replica set (CLAUDE.md 5.3, pasos 3–6).
/// Los repositorios de escritura toman la sesión de <see cref="SesionMongo"/>.
/// </summary>
public sealed class UnidadDeTrabajoMongo(MongoContexto contexto, SesionMongo sesion, IOptions<MongoOpciones> opciones) : IUnidadDeTrabajo
{
    public async Task EjecutarAsync(Func<CancellationToken, Task> operacion, CancellationToken ct)
    {
        if (!opciones.Value.Transacciones || sesion.Actual is not null)
        {
            await operacion(ct);
            return;
        }

        using var handle = await contexto.Cliente.StartSessionAsync(cancellationToken: ct);
        sesion.Actual = handle;
        try
        {
            await handle.WithTransactionAsync(
                async (_, token) =>
                {
                    await operacion(token);
                    return true;
                },
                new TransactionOptions(readPreference: ReadPreference.Primary, writeConcern: WriteConcern.WMajority),
                ct);
        }
        finally
        {
            sesion.Actual = null;
        }
    }
}
