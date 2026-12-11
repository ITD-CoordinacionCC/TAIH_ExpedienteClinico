using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Bson.IO;
using MongoDB.Driver;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;
using TAIH_ExpedienteClinico.Infrastructure.Persistencia;

namespace TAIH_ExpedienteClinico.Infrastructure.Servicios;

/// <summary>Sección <c>Respaldos</c> (CU-23).</summary>
public class RespaldosOpciones
{
    public const string Seccion = "Respaldos";

    /// <summary>Carpeta de los archivos de respaldo (relativa a la carpeta de la API o absoluta).</summary>
    public string Directorio { get; set; } = "respaldos";

    /// <summary>Cada cuántas horas se hace un respaldo AUTOMATICO. 0 lo desactiva.</summary>
    public int IntervaloHoras { get; set; } = 24;
}

/// <summary>
/// Respaldo lógico: un .zip con cada colección (incluido GridFS) en Extended JSON canónico, una línea por documento,
/// y un manifiesto con los conteos. Restaurar reemplaza las colecciones y verifica hash y conteos (CU-23).
/// No incluye la colección <c>respaldos</c>, que es la bitácora de esta misma operación.
/// </summary>
public sealed class ServicioRespaldosMongo(
    MongoContexto contexto,
    InicializadorMongo inicializador,
    IOptions<RespaldosOpciones> opciones,
    IHostEnvironment entorno,
    TimeProvider reloj,
    ILogger<ServicioRespaldosMongo> logger) : IServicioRespaldos
{
    private const string Manifiesto = "manifiesto.json";
    private const string Extension = ".jsonl";
    private static readonly JsonWriterSettings Canonico = new() { OutputMode = JsonOutputMode.CanonicalExtendedJson };

    public async Task<ResultadoRespaldo> GenerarAsync(CancellationToken ct)
    {
        var directorio = Path.GetFullPath(opciones.Value.Directorio, entorno.ContentRootPath);
        var ruta = Path.Combine(directorio, $"respaldo-{reloj.GetUtcNow():yyyyMMdd-HHmmss}.zip");
        try
        {
            Directory.CreateDirectory(directorio);
            var conteos = new Dictionary<string, long>();

            await using (var archivo = File.Create(ruta))
            using (var zip = new ZipArchive(archivo, ZipArchiveMode.Create))
            {
                foreach (var nombre in await ColeccionesAsync(ct))
                {
                    conteos[nombre] = await EscribirColeccionAsync(zip, nombre, ct);
                }

                await using var flujo = zip.CreateEntry(Manifiesto).Open();
                await JsonSerializer.SerializeAsync(flujo, conteos, cancellationToken: ct);
            }

            return new ResultadoRespaldo(true, ruta, new FileInfo(ruta).Length, await HashAsync(ruta, ct), null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or MongoException)
        {
            logger.LogError(ex, "Falló el respaldo en {Ruta}.", ruta);
            return new ResultadoRespaldo(false, ruta, 0, string.Empty, ex.Message);
        }
    }

    public async Task<ResultadoRestauracion> RestaurarAsync(Domain.Entidades.Respaldo respaldo, CancellationToken ct)
    {
        if (!File.Exists(respaldo.Ruta))
        {
            return new ResultadoRestauracion(false, false, $"No existe el archivo {respaldo.Ruta}.");
        }

        if (await HashAsync(respaldo.Ruta, ct) != respaldo.Sha256)
        {
            return new ResultadoRestauracion(false, false, "El hash del archivo no coincide: el respaldo está alterado o dañado.");
        }

        using var zip = ZipFile.OpenRead(respaldo.Ruta);
        var esperados = await LeerManifiestoAsync(zip, ct);
        var restaurados = new Dictionary<string, long>();

        foreach (var (nombre, _) in esperados)
        {
            var entrada = zip.GetEntry(nombre + Extension)!;
            restaurados[nombre] = await RestaurarColeccionAsync(nombre, entrada, ct);
        }

        await inicializador.CrearIndicesAsync(ct);

        var integridad = esperados.All(e => restaurados.GetValueOrDefault(e.Key) == e.Value);
        return new ResultadoRestauracion(true, integridad, integridad ? null : "Los conteos restaurados no coinciden con el manifiesto.");
    }

    private async Task<List<string>> ColeccionesAsync(CancellationToken ct)
    {
        var nombres = await (await contexto.Escritura.ListCollectionNamesAsync(cancellationToken: ct)).ToListAsync(ct);
        return nombres.Where(n => n != NombresColecciones.Respaldos && !n.StartsWith("system.", StringComparison.Ordinal)).Order().ToList();
    }

    private async Task<long> EscribirColeccionAsync(ZipArchive zip, string nombre, CancellationToken ct)
    {
        var coleccion = contexto.Escritura.GetCollection<BsonDocument>(nombre);
        await using var escritor = new StreamWriter(zip.CreateEntry(nombre + Extension).Open(), Encoding.UTF8);
        long total = 0;
        using var cursor = await coleccion.Find(FilterDefinition<BsonDocument>.Empty).ToCursorAsync(ct);
        while (await cursor.MoveNextAsync(ct))
        {
            foreach (var documento in cursor.Current)
            {
                await escritor.WriteLineAsync(documento.ToJson(Canonico));
                total++;
            }
        }

        return total;
    }

    private async Task<long> RestaurarColeccionAsync(string nombre, ZipArchiveEntry entrada, CancellationToken ct)
    {
        await contexto.Escritura.DropCollectionAsync(nombre, ct);
        var coleccion = contexto.Escritura.GetCollection<BsonDocument>(nombre);

        using var lector = new StreamReader(entrada.Open(), Encoding.UTF8);
        var lote = new List<BsonDocument>();
        long total = 0;
        while (await lector.ReadLineAsync(ct) is { } linea)
        {
            if (string.IsNullOrWhiteSpace(linea))
            {
                continue;
            }

            lote.Add(BsonDocument.Parse(linea));
            if (lote.Count == 500)
            {
                total += await InsertarLoteAsync(coleccion, lote, ct);
            }
        }

        return total + await InsertarLoteAsync(coleccion, lote, ct);
    }

    private static async Task<long> InsertarLoteAsync(IMongoCollection<BsonDocument> coleccion, List<BsonDocument> lote, CancellationToken ct)
    {
        if (lote.Count == 0)
        {
            return 0;
        }

        await coleccion.InsertManyAsync(lote, cancellationToken: ct);
        var insertados = lote.Count;
        lote.Clear();
        return insertados;
    }

    private static async Task<Dictionary<string, long>> LeerManifiestoAsync(ZipArchive zip, CancellationToken ct)
    {
        await using var flujo = zip.GetEntry(Manifiesto)!.Open();
        return await JsonSerializer.DeserializeAsync<Dictionary<string, long>>(flujo, cancellationToken: ct) ?? [];
    }

    private static async Task<string> HashAsync(string ruta, CancellationToken ct)
    {
        await using var flujo = File.OpenRead(ruta);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(flujo, ct));
    }
}
