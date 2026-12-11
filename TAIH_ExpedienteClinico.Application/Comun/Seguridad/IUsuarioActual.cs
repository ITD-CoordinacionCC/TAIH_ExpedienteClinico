using TAIH_ExpedienteClinico.Domain.Catalogos;

namespace TAIH_ExpedienteClinico.Application.Comun.Seguridad;

/// <summary>
/// Identidad de quien llama, tomada de los claims del JWT de Seguridad (CLAUDE.md 14.2).
/// <c>rol</c> y <c>modulo</c> pueden venir repetidos (lista) si el usuario tiene roles de varios módulos:
/// por eso se exponen como listas y nunca se toma "el primero".
/// </summary>
public interface IUsuarioActual
{
    bool EstaAutenticado { get; }

    /// <summary>Todos los valores del claim <c>rol</c> (<c>SERVICIO</c>, <c>EXP_*</c> y roles de otros módulos).</summary>
    IReadOnlyList<string> Roles { get; }

    /// <summary>Todos los valores del claim <c>modulo</c>.</summary>
    IReadOnlyList<string> Modulos { get; }

    /// <summary>Claim <c>personalUuid</c>; los tokens de servicio no lo traen.</summary>
    string? PersonalUuid { get; }
}

public static class UsuarioActualExtensiones
{
    /// <summary>True si el token es de otro módulo (<c>rol=SERVICIO</c>).</summary>
    public static bool EsServicio(this IUsuarioActual usuario) => usuario.Roles.Contains(Seguridad.Roles.Servicio);

    /// <summary>Roles de Expediente: los valores de <c>rol</c> que empiezan con <c>EXP_</c> (14.2).</summary>
    public static IReadOnlyList<string> RolesExpediente(this IUsuarioActual usuario) =>
        usuario.Roles.Where(Seguridad.Roles.EsDeExpediente).ToList();

    /// <summary>Un usuario de Expediente: <c>modulo</c> contiene <c>EXP</c> y tiene al menos un rol <c>EXP_*</c> (14.2).</summary>
    public static bool EsUsuarioDeExpediente(this IUsuarioActual usuario) =>
        usuario.Modulos.Contains(Domain.Catalogos.Modulos.Expediente) && usuario.Roles.Any(Seguridad.Roles.EsDeExpediente);

    /// <summary>
    /// Módulo que llama con token de servicio (identifica la visibilidad de 6.3). Un token de servicio trae un solo
    /// módulo; si trae cero o varios no se puede saber quién llama y se devuelve null (la autorización lo rechaza).
    /// </summary>
    public static string? ModuloServicio(this IUsuarioActual usuario) =>
        usuario.Modulos.Count == 1 ? usuario.Modulos[0] : null;

    /// <summary>Roles en una sola línea, para bitácoras y registros.</summary>
    public static string RolesTexto(this IUsuarioActual usuario) => string.Join(",", usuario.Roles);
}

/// <summary>Toda petición declara quién puede ejecutarla. Las que no lo declaran se rechazan (403).</summary>
public interface IRequiereAutorizacion
{
    /// <summary>Basta con tener uno de estos permisos (tokens de usuario).</summary>
    IReadOnlyCollection<string> PermisosUsuario { get; }

    /// <summary>Módulos que pueden llamarla con token de servicio (vacío: ninguno).</summary>
    IReadOnlyCollection<string> ModulosServicio { get; }
}

/// <summary>La petición es sobre un paciente concreto (habilita el acceso de emergencia, CU-18).</summary>
public interface IPeticionDePaciente
{
    string PacienteUuid { get; }
}

/// <summary>La petición trae <c>moduloOrigen</c>, que debe coincidir con el claim <c>modulo</c> (regla 8).</summary>
public interface IPeticionConModuloOrigen
{
    string? ModuloOrigen { get; }
}
