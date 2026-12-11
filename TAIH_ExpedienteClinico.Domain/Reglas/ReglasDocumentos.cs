using TAIH_ExpedienteClinico.Domain.Catalogos;
using TAIH_ExpedienteClinico.Domain.Entidades;

namespace TAIH_ExpedienteClinico.Domain.Reglas;

/// <summary>Qué tipos de documento puede escribir y ver cada módulo (CLAUDE.md 4.5 y 6.3).</summary>
public static class ReglasDocumentos
{
    /// <summary>Módulos que envían documentos clínicos por EXP-5.</summary>
    public static readonly IReadOnlyList<string> ModulosClinicos =
        [Modulos.ConsultaExterna, Modulos.Urgencias, Modulos.PisoHospitalario, Modulos.Quirofano];

    /// <summary>Tipos que cualquier módulo puede leer además de los que él mismo envió (EXP-7/EXP-9).</summary>
    public static readonly IReadOnlyList<string> TiposCompartidos =
        [TiposDocumento.ResultadoImagenologia, TiposDocumento.ResultadoLaboratorio, TiposDocumento.Consentimiento];

    /// <summary>Tipos de adjunto que puede registrar un módulo por EXP-6. EXP (usuarios) puede todos.</summary>
    public static IReadOnlyList<string> TiposAdjuntoPermitidos(string modulo) => modulo switch
    {
        Modulos.Imagenologia => [TiposDocumento.ResultadoImagenologia, TiposDocumento.ResultadoLaboratorio],
        Modulos.TrabajoSocial => [TiposDocumento.NotaTrabajoSocial],
        Modulos.Expediente => TiposDocumento.Adjuntos,
        _ => []
    };

    /// <summary>
    /// Visibilidad para un token de servicio: lo que el módulo envió, más resultados y consentimientos.
    /// Trabajo Social solo ve lo suyo (Expediente no le entrega datos clínicos). Los borradores nunca.
    /// </summary>
    public static bool ModuloPuedeVer(string modulo, Documento documento)
    {
        if (documento.EsBorrador)
        {
            return false;
        }

        if (documento.ModuloOrigen == modulo)
        {
            return true;
        }

        return modulo != Modulos.TrabajoSocial && TiposCompartidos.Contains(documento.TipoDocumento);
    }
}
