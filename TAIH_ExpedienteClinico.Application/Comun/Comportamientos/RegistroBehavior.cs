using System.Diagnostics;
using MediatR;
using Microsoft.Extensions.Logging;
using TAIH_ExpedienteClinico.Application.Comun.Resultados;
using TAIH_ExpedienteClinico.Application.Comun.Seguridad;

namespace TAIH_ExpedienteClinico.Application.Comun.Comportamientos;

/// <summary>
/// Registra cada petición: nombre, quién llama, duración y códigos de error.
/// No registra el cuerpo para no escribir datos clínicos en los logs.
/// </summary>
public sealed class RegistroBehavior<TRequest, TResponse>(
    IUsuarioActual usuario,
    ILogger<RegistroBehavior<TRequest, TResponse>> logger)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
    where TResponse : IResultado
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        var cronometro = Stopwatch.StartNew();
        var respuesta = await next();
        cronometro.Stop();

        if (respuesta.EsExito)
        {
            logger.LogInformation(
                "{Peticion} OK en {Milisegundos} ms (modulo={Modulo}, rol={Rol})",
                typeof(TRequest).Name, cronometro.ElapsedMilliseconds, string.Join(",", usuario.Modulos), usuario.RolesTexto());
        }
        else
        {
            logger.LogWarning(
                "{Peticion} rechazada en {Milisegundos} ms (modulo={Modulo}, rol={Rol}): {Codigos}",
                typeof(TRequest).Name, cronometro.ElapsedMilliseconds, string.Join(",", usuario.Modulos), usuario.RolesTexto(),
                string.Join(',', respuesta.Errores.Select(e => e.Codigo)));
        }

        return respuesta;
    }
}
