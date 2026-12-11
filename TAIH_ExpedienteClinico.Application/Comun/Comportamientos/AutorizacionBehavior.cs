using MediatR;
using Microsoft.Extensions.Logging;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;
using TAIH_ExpedienteClinico.Application.Comun.Resultados;
using TAIH_ExpedienteClinico.Application.Comun.Seguridad;

namespace TAIH_ExpedienteClinico.Application.Comun.Comportamientos;

/// <summary>
/// Primer paso del pipeline (orden 401 → 403 → 400 → 404 → 409): decide si quien llama puede ejecutar la petición.
/// Tokens de servicio: por módulo (CLAUDE.md 6.3). Tokens de usuario: por permiso del rol (6.2) o por un acceso
/// de emergencia vigente sobre el paciente (CU-18). Una petición sin declaración de permisos se rechaza.
/// </summary>
public sealed class AutorizacionBehavior<TRequest, TResponse>(
    IUsuarioActual usuario,
    IMapaPermisos mapaPermisos,
    IAccesosEmergenciaRepositorio accesosEmergencia,
    IReloj reloj,
    ILogger<AutorizacionBehavior<TRequest, TResponse>> logger)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
    where TResponse : IResultadoFabrica<TResponse>
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        var error = await EvaluarAsync(request, cancellationToken);
        return error is null ? await next() : TResponse.Fallo([error]);
    }

    private async Task<Error?> EvaluarAsync(TRequest request, CancellationToken ct)
    {
        if (!usuario.EstaAutenticado)
        {
            return Errores.NoAutenticado();
        }

        if (request is not IRequiereAutorizacion requisitos)
        {
            logger.LogError("La petición {Peticion} no declara permisos; se rechaza.", typeof(TRequest).Name);
            return Errores.SinPermiso();
        }

        if (usuario.EsServicio())
        {
            return EvaluarServicio(request, requisitos);
        }

        // 14.2: los roles de Expediente son los EXP_* y el claim modulo debe contener EXP.
        if (!usuario.EsUsuarioDeExpediente())
        {
            return Errores.SinPermiso("El token no trae el módulo EXP con un rol EXP_*.");
        }

        var permisos = mapaPermisos.PermisosDe(usuario.Roles);
        if (requisitos.PermisosUsuario.Any(permisos.Contains))
        {
            return null;
        }

        if (await TieneAccesoEmergenciaAsync(request, requisitos, ct))
        {
            return null;
        }

        return Errores.SinPermiso();
    }

    private Error? EvaluarServicio(TRequest request, IRequiereAutorizacion requisitos)
    {
        var modulo = usuario.ModuloServicio();
        if (modulo is null || !requisitos.ModulosServicio.Contains(modulo))
        {
            return Errores.SinPermiso($"El módulo '{string.Join(",", usuario.Modulos)}' no puede usar esta operación.");
        }

        if (request is IPeticionConModuloOrigen conOrigen && conOrigen.ModuloOrigen != modulo)
        {
            return Errores.ModuloNoCoincide(conOrigen.ModuloOrigen, modulo);
        }

        return null;
    }

    private async Task<bool> TieneAccesoEmergenciaAsync(TRequest request, IRequiereAutorizacion requisitos, CancellationToken ct)
    {
        if (request is not IPeticionDePaciente peticionDePaciente
            || string.IsNullOrEmpty(usuario.PersonalUuid)
            || !requisitos.PermisosUsuario.Any(Permisos.ConcedidosPorEmergencia.Contains))
        {
            return false;
        }

        var vigente = await accesosEmergencia.TieneVigenteAsync(
            peticionDePaciente.PacienteUuid, usuario.PersonalUuid, reloj.AhoraUtc, ct);

        if (vigente)
        {
            logger.LogWarning(
                "Acceso EXCEPCIONAL por emergencia: personal {PersonalUuid} a paciente {PacienteUuid} ({Peticion}).",
                usuario.PersonalUuid, peticionDePaciente.PacienteUuid, typeof(TRequest).Name);
        }

        return vigente;
    }
}
