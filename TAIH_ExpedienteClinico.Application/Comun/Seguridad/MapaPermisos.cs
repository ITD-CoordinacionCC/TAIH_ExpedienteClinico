using Microsoft.Extensions.Options;

namespace TAIH_ExpedienteClinico.Application.Comun.Seguridad;

/// <summary>
/// Configuración rol → permisos (sección <c>Autorizacion:Roles</c>). Si un rol no está configurado se usa
/// la tabla por defecto de CLAUDE.md 6.2; así, si Seguridad usa otros nombres de rol, basta con configurarlos.
/// </summary>
public class AutorizacionOpciones
{
    public const string Seccion = "Autorizacion";

    public Dictionary<string, string[]> Roles { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>Resuelve los permisos de los roles de un usuario (unión de todos sus roles <c>EXP_*</c>).</summary>
public interface IMapaPermisos
{
    IReadOnlySet<string> PermisosDe(IEnumerable<string> roles);
}

public sealed class MapaPermisos(IOptions<AutorizacionOpciones> opciones) : IMapaPermisos
{
    private static readonly Dictionary<string, string[]> PorDefecto = new(StringComparer.Ordinal)
    {
        [Seguridad.Roles.Registro] =
        [
            Permisos.PacienteBuscar, Permisos.PacienteCrear, Permisos.PacienteEditar, Permisos.FichaLeer,
            Permisos.HistorialLeer, Permisos.AdjuntoRegistrar, Permisos.FallecimientoRegistrar
        ],
        [Seguridad.Roles.Medico] =
        [
            Permisos.PacienteBuscar, Permisos.FichaLeer, Permisos.HistoriaEscribir, Permisos.NotaMedicaEscribir,
            Permisos.ConsentimientoRegistrar, Permisos.AdjuntoRegistrar, Permisos.DocumentoLeer, Permisos.ResumenLeer,
            Permisos.HistorialLeer, Permisos.Firmar, Permisos.AddendumSolicitar, Permisos.EmergenciaSolicitar,
            Permisos.FallecimientoRegistrar
        ],
        [Seguridad.Roles.Enfermeria] =
        [
            Permisos.PacienteBuscar, Permisos.NotaEnfermeriaEscribir, Permisos.ResumenLeer, Permisos.DocumentoLeer,
            Permisos.Firmar, Permisos.AddendumSolicitar
        ],
        [Seguridad.Roles.Responsable] =
        [
            Permisos.PacienteBuscar, Permisos.FichaLeer, Permisos.DocumentoLeer, Permisos.Clasificar, Permisos.Depurar,
            Permisos.AddendumAutorizar, Permisos.EmergenciaRevisar, Permisos.SolicitudAtender, Permisos.Reportes
        ],
        [Seguridad.Roles.Admin] = [Permisos.Respaldar]
    };

    private readonly Dictionary<string, string[]> _configurados = opciones.Value.Roles;

    /// <summary>
    /// El token no trae permisos (14.2): se calculan aquí. Solo cuentan los roles <c>EXP_*</c>;
    /// un rol configurado en <c>Autorizacion:Roles</c> reemplaza al de la tabla por defecto.
    /// </summary>
    public IReadOnlySet<string> PermisosDe(IEnumerable<string> roles)
    {
        var permisos = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rol in roles.Where(Seguridad.Roles.EsDeExpediente))
        {
            if (_configurados.TryGetValue(rol, out var configurados) || PorDefecto.TryGetValue(rol, out configurados))
            {
                permisos.UnionWith(configurados);
            }
        }

        return permisos;
    }
}
