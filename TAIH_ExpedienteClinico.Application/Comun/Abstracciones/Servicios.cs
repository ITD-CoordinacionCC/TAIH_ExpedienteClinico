using MongoDB.Bson;

namespace TAIH_ExpedienteClinico.Application.Comun.Abstracciones;

/// <summary>Reloj del sistema. Hora local = Durango (America/Mexico_City), sin zona.</summary>
public interface IReloj
{
    DateTime AhoraUtc { get; }

    /// <summary>Fecha local de hoy.</summary>
    DateOnly HoyLocal { get; }

    /// <summary>Convierte un instante UTC a <c>yyyy-MM-ddTHH:mm:ss</c> en hora local.</summary>
    string ALocal(DateTime utc);

    /// <summary>Convierte una fecha/hora local (sin zona) a UTC.</summary>
    DateTime AUtc(DateTime local);
}

/// <summary>Genera folios con contador anual atómico (colección <c>contadores</c>).</summary>
public interface IGeneradorFolios
{
    Task<string> SiguienteAsync(string serie, CancellationToken ct);
}

/// <summary>Ejecuta varias escrituras como una transacción (replica set).</summary>
public interface IUnidadDeTrabajo
{
    Task EjecutarAsync(Func<CancellationToken, Task> operacion, CancellationToken ct);
}

/// <summary>Binarios de documentos y copias (GridFS, bucket <c>archivos</c>).</summary>
public interface IAlmacenArchivos
{
    Task<ObjectId> GuardarAsync(string nombre, string tipoMime, byte[] contenido, CancellationToken ct);

    Task<byte[]?> DescargarAsync(ObjectId id, CancellationToken ct);

    Task EliminarAsync(ObjectId id, CancellationToken ct);
}

/// <summary>Se lanza cuando un insert viola un índice único (carrera entre dos peticiones iguales).</summary>
public sealed class RegistroDuplicadoException(string mensaje, Exception? interna = null) : Exception(mensaje, interna);
