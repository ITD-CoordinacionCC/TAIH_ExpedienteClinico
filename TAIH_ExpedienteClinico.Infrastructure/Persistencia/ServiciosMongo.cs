using MongoDB.Bson;
using MongoDB.Driver;
using MongoDB.Driver.GridFS;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;
using TAIH_ExpedienteClinico.Domain.Entidades;
using TAIH_ExpedienteClinico.Domain.Reglas;

namespace TAIH_ExpedienteClinico.Infrastructure.Persistencia;

/// <summary>
/// Folios con contador anual atómico: <c>FindOneAndUpdate($inc, upsert, ReturnDocument.After)</c> sobre el primario.
/// Va fuera de la transacción a propósito: un número perdido es aceptable; dos iguales no.
/// </summary>
public sealed class GeneradorFoliosMongo(MongoContexto contexto, IReloj reloj) : IGeneradorFolios
{
    private readonly IMongoCollection<Contador> _contadores = contexto.ColeccionEscritura<Contador>(NombresColecciones.Contadores);

    public async Task<string> SiguienteAsync(string serie, CancellationToken ct)
    {
        var anio = reloj.HoyLocal.Year;
        var contador = await _contadores.FindOneAndUpdateAsync(
            Builders<Contador>.Filter.Eq(c => c.Id, Folios.LlaveContador(serie, anio)),
            Builders<Contador>.Update.Inc(c => c.Valor, 1),
            new FindOneAndUpdateOptions<Contador> { IsUpsert = true, ReturnDocument = ReturnDocument.After },
            ct);
        return Folios.Formatear(serie, anio, contador.Valor);
    }
}

/// <summary>Binarios en GridFS (bucket <c>archivos</c>), en el primario.</summary>
public sealed class AlmacenArchivosGridFs(MongoContexto contexto) : IAlmacenArchivos
{
    private readonly GridFSBucket _bucket = new(contexto.Escritura, new GridFSBucketOptions { BucketName = NombresColecciones.BucketArchivos });

    public Task<ObjectId> GuardarAsync(string nombre, string tipoMime, byte[] contenido, CancellationToken ct) =>
        _bucket.UploadFromBytesAsync(nombre, contenido, new GridFSUploadOptions { Metadata = new BsonDocument("tipoMime", tipoMime) }, ct);

    public async Task<byte[]?> DescargarAsync(ObjectId id, CancellationToken ct)
    {
        try
        {
            return await _bucket.DownloadAsBytesAsync(id, cancellationToken: ct);
        }
        catch (GridFSFileNotFoundException)
        {
            return null;
        }
    }

    public async Task EliminarAsync(ObjectId id, CancellationToken ct)
    {
        try
        {
            await _bucket.DeleteAsync(id, ct);
        }
        catch (GridFSFileNotFoundException)
        {
            // Ya no existe: nada que limpiar.
        }
    }
}
