using System.Text.Json;
using System.Text.Json.Nodes;
using MongoDB.Bson;
using MongoDB.Bson.IO;

namespace TAIH_ExpedienteClinico.Application.Comun;

/// <summary>Convierte el <c>contenido</c> libre entre JSON (API) y BSON (Mongo) sin perder campos.</summary>
public static class ConversorJson
{
    private static readonly JsonWriterSettings Relajado = new() { OutputMode = JsonOutputMode.RelaxedExtendedJson };

    public static BsonDocument ABson(JsonElement json) => BsonDocument.Parse(json.GetRawText());

    public static JsonNode? AJson(BsonDocument? documento) =>
        documento is null ? null : JsonNode.Parse(documento.ToJson(Relajado));

    /// <summary>Texto u objeto JSON (lo único que acepta el validador) → valor BSON; null si no viene.</summary>
    public static BsonValue? ABsonValor(JsonElement? json) => json switch
    {
        { ValueKind: JsonValueKind.String } texto => new BsonString(texto.GetString()),
        { ValueKind: JsonValueKind.Object } objeto => ABson(objeto),
        _ => null
    };

    /// <summary>Valor BSON guardado (texto u objeto) → JSON de respuesta. El null de Mongo se devuelve como null.</summary>
    public static JsonNode? AJsonValor(BsonValue? valor) => valor switch
    {
        BsonString texto => JsonValue.Create(texto.Value),
        BsonDocument documento => AJson(documento),
        _ => null
    };
}
