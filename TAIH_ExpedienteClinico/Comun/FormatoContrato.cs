using System.Text.Json;
using System.Text.Json.Serialization;
using TAIH_ExpedienteClinico.Application.Comun.Resultados;

namespace TAIH_ExpedienteClinico.Api.Comun;

/// <summary>Cuerpo de petición del contrato: <c>{ "data": { "type": "...", "attributes": { ... } } }</c>.</summary>
public sealed record Peticion<T>([property: JsonPropertyName("data")] DatosPeticion<T>? Data);

public sealed record DatosPeticion<T>(
    [property: JsonPropertyName("type")] string? Type,
    [property: JsonPropertyName("attributes")] T? Attributes);

/// <summary>Respuesta de éxito del contrato. <c>attributes</c> es objeto o arreglo.</summary>
public sealed record RespuestaExito(
    [property: JsonPropertyName("data")] DatosRespuesta Data);

public sealed record DatosRespuesta(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("attributes")] object? Attributes);

/// <summary>Respuesta de error del contrato: <c>{ "errors": [ { code, title, detail, status } ] }</c>.</summary>
public sealed record RespuestaError([property: JsonPropertyName("errors")] IReadOnlyList<ErrorJson> Errors)
{
    public static RespuestaError De(IEnumerable<Error> errores) =>
        new(errores.Select(e => new ErrorJson(e.Codigo, e.Titulo, e.Detalle, e.Estado)).ToList());

    public static RespuestaError De(Error error) => De([error]);
}

public sealed record ErrorJson(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("detail")] string Detail,
    [property: JsonPropertyName("status")] int Status);

/// <summary>Escribe errores del contrato fuera de MVC (middleware, JWT, rate limiting).</summary>
public static class EscritorErrores
{
    private static readonly JsonSerializerOptions Opciones = new(JsonSerializerDefaults.Web);

    public static Task EscribirAsync(HttpContext contexto, Error error)
    {
        contexto.Response.StatusCode = error.Estado;
        contexto.Response.ContentType = "application/json; charset=utf-8";
        return contexto.Response.WriteAsync(JsonSerializer.Serialize(RespuestaError.De(error), Opciones));
    }
}
