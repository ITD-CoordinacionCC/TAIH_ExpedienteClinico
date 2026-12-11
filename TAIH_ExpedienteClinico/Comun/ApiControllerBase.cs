using MediatR;
using Microsoft.AspNetCore.Mvc;
using TAIH_ExpedienteClinico.Application.Comun.Resultados;
using TAIH_ExpedienteClinico.Application.Features.Documentos;

namespace TAIH_ExpedienteClinico.Api.Comun;

/// <summary>
/// Base de los controladores: solo desenvuelven la petición, llaman a MediatR y traducen el <see cref="Result{T}"/>
/// al formato del contrato. Sin lógica de negocio.
/// </summary>
[ApiController]
[Produces("application/json")]
public abstract class ApiControllerBase(ISender mediator) : ControllerBase
{
    protected ISender Mediator { get; } = mediator;

    /// <summary>Envía la petición y responde 200/201 con <c>{ data: { type, attributes } }</c> o los errores.</summary>
    protected async Task<IActionResult> EnviarAsync<T>(IRequest<Result<T>> peticion, string tipo, CancellationToken ct)
    {
        var resultado = await Mediator.Send(peticion, ct);
        return resultado.EsExito
            ? StatusCode(resultado.EstadoExito, new RespuestaExito(new DatosRespuesta(tipo, resultado.Valor)))
            : Errores(resultado.Errores);
    }

    /// <summary>Envía la petición y responde el archivo binario.</summary>
    protected async Task<IActionResult> DescargarAsync(IRequest<Result<ArchivoDescargable>> peticion, CancellationToken ct)
    {
        var resultado = await Mediator.Send(peticion, ct);
        return resultado.EsExito
            ? File(resultado.Valor!.Contenido, resultado.Valor.TipoMime, resultado.Valor.Nombre)
            : Errores(resultado.Errores);
    }

    /// <summary>Saca <c>data.attributes</c> del cuerpo; si falta, devuelve el 400 correspondiente.</summary>
    protected IActionResult? Desenvolver<T>(Peticion<T>? cuerpo, out T atributos)
        where T : class
    {
        atributos = default!;
        if (cuerpo?.Data?.Attributes is not { } valor)
        {
            return Errores([Application.Comun.Resultados.Errores.DatoInvalido(
                "data.attributes", "El cuerpo debe tener la forma { \"data\": { \"type\": \"...\", \"attributes\": { ... } } }.", "CUERPO_INVALIDO")]);
        }

        atributos = valor;
        return null;
    }

    private ObjectResult Errores(IReadOnlyList<Error> errores) =>
        StatusCode(errores[0].Estado, RespuestaError.De(errores));
}
