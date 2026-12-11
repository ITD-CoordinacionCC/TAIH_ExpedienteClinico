using TAIH_ExpedienteClinico.Application.Comun.Seguridad;

namespace TAIH_ExpedienteClinico.Api.Comun;

/// <summary>
/// Lee la identidad de los claims del JWT validado. <c>rol</c> y <c>modulo</c> pueden venir como lista (14.2):
/// se exponen todos los valores, nunca solo el primero.
/// </summary>
public sealed class UsuarioActualHttp(IHttpContextAccessor accesor) : IUsuarioActual
{
    public bool EstaAutenticado => accesor.HttpContext?.User.Identity?.IsAuthenticated == true;

    public IReadOnlyList<string> Roles => Valores(AutenticacionSeguridad.ClaimRol);

    public IReadOnlyList<string> Modulos => Valores(AutenticacionSeguridad.ClaimModulo);

    public string? PersonalUuid =>
        accesor.HttpContext?.User.FindFirst(AutenticacionSeguridad.ClaimPersonalUuid)?.Value;

    private IReadOnlyList<string> Valores(string tipo) =>
        accesor.HttpContext?.User.FindAll(tipo)
            .Select(c => c.Value)
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Distinct(StringComparer.Ordinal)
            .ToList() ?? [];
}
