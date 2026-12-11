using MongoDB.Driver;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;

namespace TAIH_ExpedienteClinico.Infrastructure.Persistencia;

/// <summary>
/// Base de los repositorios de ESCRITURA (primario). Si hay una transacción abierta usa su sesión,
/// y traduce las violaciones de índice único a <see cref="RegistroDuplicadoException"/>.
/// </summary>
public abstract class RepositorioBase<T>(MongoContexto contexto, SesionMongo sesion, string coleccion)
{
    protected IMongoCollection<T> Coleccion { get; } = contexto.ColeccionEscritura<T>(coleccion);

    protected IFindFluent<T, T> Buscar(FilterDefinition<T> filtro) =>
        sesion.Actual is { } s ? Coleccion.Find(s, filtro) : Coleccion.Find(filtro);

    protected async Task InsertarDocumentoAsync(T documento, CancellationToken ct)
    {
        try
        {
            if (sesion.Actual is { } s)
            {
                await Coleccion.InsertOneAsync(s, documento, cancellationToken: ct);
            }
            else
            {
                await Coleccion.InsertOneAsync(documento, cancellationToken: ct);
            }
        }
        catch (MongoWriteException ex) when (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            throw new RegistroDuplicadoException($"Registro duplicado en {Coleccion.CollectionNamespace.CollectionName}.", ex);
        }
        catch (MongoCommandException ex) when (ex.Code == CodigoLlaveDuplicada)
        {
            throw new RegistroDuplicadoException($"Registro duplicado en {Coleccion.CollectionNamespace.CollectionName}.", ex);
        }
    }

    protected Task ReemplazarDocumentoAsync(FilterDefinition<T> filtro, T documento, CancellationToken ct) =>
        sesion.Actual is { } s
            ? Coleccion.ReplaceOneAsync(s, filtro, documento, cancellationToken: ct)
            : Coleccion.ReplaceOneAsync(filtro, documento, cancellationToken: ct);

    protected Task<UpdateResult> ActualizarUnoAsync(FilterDefinition<T> filtro, UpdateDefinition<T> cambios, CancellationToken ct) =>
        sesion.Actual is { } s
            ? Coleccion.UpdateOneAsync(s, filtro, cambios, cancellationToken: ct)
            : Coleccion.UpdateOneAsync(filtro, cambios, cancellationToken: ct);

    protected Task<UpdateResult> ActualizarVariosAsync(FilterDefinition<T> filtro, UpdateDefinition<T> cambios, CancellationToken ct) =>
        sesion.Actual is { } s
            ? Coleccion.UpdateManyAsync(s, filtro, cambios, cancellationToken: ct)
            : Coleccion.UpdateManyAsync(filtro, cambios, cancellationToken: ct);

    private const int CodigoLlaveDuplicada = 11000;
}
