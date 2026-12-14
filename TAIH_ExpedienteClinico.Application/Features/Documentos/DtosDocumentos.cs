using System.Text.Json.Nodes;
using TAIH_ExpedienteClinico.Application.Comun;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;
using TAIH_ExpedienteClinico.Application.Comun.Seguridad;
using TAIH_ExpedienteClinico.Domain.Catalogos;
using TAIH_ExpedienteClinico.Domain.Entidades;
using TAIH_ExpedienteClinico.Domain.Reglas;

namespace TAIH_ExpedienteClinico.Application.Features.Documentos;

/// <summary>Respuesta de EXP-5, EXP-6 y de la captura propia.</summary>
public sealed record DocumentoRegistradoDto(string FolioDocumento, string Estado);

/// <summary>EXP-7 y renglón de EXP-9 (campos del contrato más los de adjuntos).</summary>
public sealed record DocumentoDto(
    string FolioDocumento,
    string PacienteUuid,
    string Categoria,
    string TipoDocumento,
    string? TipoNota,
    string ModuloOrigen,
    string FolioReferencia,
    string AutorPersonalUuid,
    string? FechaHora,
    string? FechaDocumento,
    string? Titulo,
    string? FolioOrden,
    JsonNode? ReferenciaImagenes,
    string Estado,
    string? FirmadoEn,
    string? FirmadoPorPersonalUuid,
    JsonNode? Contenido,
    ArchivoDto? Archivo,
    IReadOnlyList<AddendumDto> Addenda);

public sealed record ArchivoDto(string Nombre, string TipoMime, long TamanoBytes, string Sha256);

public sealed record AddendumDto(
    string AddendumId,
    string Texto,
    string AutorPersonalUuid,
    string AutorizadoPorPersonalUuid,
    string SolicitudId,
    string FechaHora,
    string Motivo);

/// <summary>Un binario listo para descargar.</summary>
public sealed record ArchivoDescargable(string Nombre, string TipoMime, byte[] Contenido);

public static class MapeoDocumento
{
    public static DocumentoDto ADto(Documento d, IReloj reloj) => new(
        d.FolioDocumento,
        d.PacienteUuid,
        d.Categoria,
        d.TipoDocumento,
        d.TipoNota,
        d.ModuloOrigen,
        d.FolioReferencia,
        d.AutorPersonalUuid,
        d.FechaHora,
        d.FechaDocumento,
        d.Titulo,
        d.FolioOrden,
        ConversorJson.AJsonValor(d.ReferenciaImagenes),
        d.Estado,
        d.FirmadoEn is { } firmado ? reloj.ALocal(firmado) : null,
        d.FirmadoPorPersonalUuid,
        ConversorJson.AJson(d.Contenido),
        d.Archivo is { } a ? new ArchivoDto(a.Nombre, a.TipoMime, a.TamanoBytes, a.Sha256) : null,
        d.Addenda.Select(x => ADto(x, reloj)).ToList());

    public static AddendumDto ADto(Addendum a, IReloj reloj) => new(
        a.AddendumId.ToString("D"),
        a.Texto,
        a.AutorPersonalUuid,
        a.AutorizadoPorPersonalUuid,
        a.SolicitudId.ToString(),
        reloj.ALocal(a.FechaHora),
        a.Motivo);
}

/// <summary>Quién puede ver un documento concreto (CLAUDE.md 6.3 y 6.4).</summary>
public static class VisibilidadDocumentos
{
    public static bool PuedeVer(IUsuarioActual usuario, Documento documento)
    {
        if (usuario.EsServicio())
        {
            return usuario.ModuloServicio() is { } modulo && ReglasDocumentos.ModuloPuedeVer(modulo, documento);
        }

        // Un borrador solo lo ve su autor.
        if (documento.EsBorrador && documento.AutorPersonalUuid != usuario.PersonalUuid)
        {
            return false;
        }

        // Enfermería no ve la historia clínica completa (CLAUDE.md 12, punto 5), salvo que además tenga otro rol de Expediente.
        var soloEnfermeria = usuario.RolesExpediente().All(r => r == Roles.Enfermeria);
        return !(soloEnfermeria && documento.TipoDocumento == TiposDocumento.HistoriaClinica);
    }
}

/// <summary>Permiso de escritura de usuario según el tipo de documento clínico.</summary>
public static class PermisosDocumento
{
    public static readonly IReadOnlyList<string> Escritura =
    [
        Permisos.HistoriaEscribir, Permisos.NotaMedicaEscribir, Permisos.NotaEnfermeriaEscribir, Permisos.ConsentimientoRegistrar
    ];

    /// <summary>
    /// Notas anestésicas, postoperatorias e incidencias quirúrgicas las escribe un médico (EXP_NOTA_MEDICA_ESCRIBIR).
    /// Un tipo desconocido exige cualquier permiso de escritura; después la validación lo rechaza con 400.
    /// </summary>
    public static IReadOnlyCollection<string> ParaEscribir(string? tipoDocumento) => tipoDocumento switch
    {
        TiposDocumento.HistoriaClinica => [Permisos.HistoriaEscribir],
        TiposDocumento.NotaEnfermeria => [Permisos.NotaEnfermeriaEscribir],
        TiposDocumento.Consentimiento => [Permisos.ConsentimientoRegistrar],
        TiposDocumento.NotaMedica or TiposDocumento.NotaAnestesica or TiposDocumento.NotaPostoperatoria
            or TiposDocumento.IncidenciaQuirurgica => [Permisos.NotaMedicaEscribir],
        _ => Escritura
    };
}
