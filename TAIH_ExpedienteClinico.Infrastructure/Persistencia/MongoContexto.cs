using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Conventions;
using MongoDB.Bson.Serialization.Serializers;
using MongoDB.Driver;
using TAIH_ExpedienteClinico.Domain.Entidades;

namespace TAIH_ExpedienteClinico.Infrastructure.Persistencia;

/// <summary>Sección <c>Mongo</c>. La cadena de conexión es secreta: User Secrets o <c>MONGO_CONNECTION_STRING</c>.</summary>
public class MongoOpciones
{
    public const string Seccion = "Mongo";

    public string ConnectionString { get; set; } = string.Empty;

    public string Database { get; set; } = "hospital_expediente";

    /// <summary>Transacciones multi-colección (requieren replica set). Apagar solo con un Mongo de un nodo.</summary>
    public bool Transacciones { get; set; } = true;

    /// <summary>Siembra el paciente y personal de ejemplo de CLAUDE.md 11 (solo desarrollo).</summary>
    public bool SembrarDatosDemo { get; set; }
}

/// <summary>
/// Réplica de lectura (CLAUDE.md 1.1): <see cref="Escritura"/> lee y escribe en el PRIMARIO (Commands);
/// <see cref="Lectura"/> lee del SECUNDARIO si hay uno disponible (Queries). Ambos sobre la misma base.
/// </summary>
public sealed class MongoContexto
{
    public MongoContexto(IMongoClient cliente, string nombreBase)
    {
        Cliente = cliente;
        var baseDatos = cliente.GetDatabase(nombreBase);
        Escritura = baseDatos
            .WithReadPreference(ReadPreference.Primary)
            .WithWriteConcern(WriteConcern.WMajority);
        Lectura = baseDatos.WithReadPreference(ReadPreference.SecondaryPreferred);
    }

    public IMongoClient Cliente { get; }

    public IMongoDatabase Escritura { get; }

    public IMongoDatabase Lectura { get; }

    public IMongoCollection<T> ColeccionEscritura<T>(string nombre) => Escritura.GetCollection<T>(nombre);

    public IMongoCollection<T> ColeccionLectura<T>(string nombre) => Lectura.GetCollection<T>(nombre);
}

/// <summary>Mapeo BSON del dominio: camelCase, ignora campos extra y GUID estándar. Se registra una sola vez.</summary>
public static class ConfiguracionBson
{
    private static readonly Lock Candado = new();
    private static bool _registrado;

    public static void Registrar()
    {
        lock (Candado)
        {
            if (_registrado)
            {
                return;
            }

            var convenciones = new ConventionPack
            {
                new CamelCaseElementNameConvention(),
                new IgnoreExtraElementsConvention(true)
            };
            var espacioDominio = typeof(Paciente).Namespace!;
            ConventionRegistry.Register("expediente", convenciones, t => t.Namespace == espacioDominio);
            BsonSerializer.TryRegisterSerializer(new GuidSerializer(GuidRepresentation.Standard));
            _registrado = true;
        }
    }
}
