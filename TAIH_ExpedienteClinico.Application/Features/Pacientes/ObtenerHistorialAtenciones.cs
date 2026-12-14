using System.Text.Json.Serialization;
using FluentValidation;
using MediatR;
using MongoDB.Bson;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;
using TAIH_ExpedienteClinico.Application.Comun.Resultados;
using TAIH_ExpedienteClinico.Application.Comun.Seguridad;
using TAIH_ExpedienteClinico.Application.Comun.Validacion;
using TAIH_ExpedienteClinico.Domain.Catalogos;
using TAIH_ExpedienteClinico.Domain.Entidades;

namespace TAIH_ExpedienteClinico.Application.Features.Pacientes;

/// <summary>
/// CU-21. Historial de atenciones calculado desde <c>documentos</c> (clínicos, no borradores), del más reciente al más antiguo.
/// El diagnóstico principal solo se muestra a quien puede leer documentos (Registro no ve diagnósticos, Anexo C).
/// </summary>
public sealed record ObtenerHistorialAtencionesQuery(string PacienteUuid)
    : IRequest<Result<IReadOnlyList<AtencionDto>>>, IRequiereAutorizacion, IPeticionDePaciente
{
    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.HistorialLeer];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => [];
}

public sealed record AtencionDto(
    string FolioDocumento,
    string Fecha,
    string Servicio,
    string TipoDocumento,
    string? TipoNota,
    DiagnosticoPrincipalDto? DiagnosticoPrincipal,
    string MedicoPersonalUuid,
    string? MedicoNombre);

public sealed record DiagnosticoPrincipalDto(string? CodigoCie10, string? Descripcion);

public sealed class ObtenerHistorialAtencionesValidator : AbstractValidator<ObtenerHistorialAtencionesQuery>
{
    public ObtenerHistorialAtencionesValidator() => RuleFor(q => q.PacienteUuid).EsUuidValido();
}

public sealed class ObtenerHistorialAtencionesHandler(
    IPacientesLectura pacientes,
    IDocumentosLectura documentos,
    IPersonalClient personal,
    IUsuarioActual usuario,
    IMapaPermisos mapaPermisos)
    : IRequestHandler<ObtenerHistorialAtencionesQuery, Result<IReadOnlyList<AtencionDto>>>
{
    public async Task<Result<IReadOnlyList<AtencionDto>>> Handle(ObtenerHistorialAtencionesQuery request, CancellationToken cancellationToken)
    {
        if (await pacientes.ObtenerPorUuidAsync(request.PacienteUuid, cancellationToken) is null)
        {
            return Errores.PacienteNoEncontrado(request.PacienteUuid);
        }

        var clinicos = await documentos.ListarPorPacienteAsync(
            request.PacienteUuid, null, null, CategoriasDocumento.Clinico, cancellationToken);
        var verDiagnosticos = mapaPermisos.PermisosDe(usuario.Roles).Contains(Permisos.DocumentoLeer);

        var nombres = new Dictionary<string, string?>();
        var atenciones = new List<AtencionDto>();
        foreach (var documento in clinicos.Where(d => !d.EsBorrador))
        {
            if (!nombres.TryGetValue(documento.AutorPersonalUuid, out var nombre))
            {
                nombre = (await personal.ObtenerAsync(documento.AutorPersonalUuid, cancellationToken))?.NombreCompleto;
                nombres[documento.AutorPersonalUuid] = nombre;
            }

            atenciones.Add(new AtencionDto(
                documento.FolioDocumento,
                documento.FechaOrden,
                documento.ModuloOrigen,
                documento.TipoDocumento,
                documento.TipoNota,
                verDiagnosticos ? DiagnosticoPrincipal(documento) : null,
                documento.AutorPersonalUuid,
                nombre));
        }

        return Result<IReadOnlyList<AtencionDto>>.Exito(atenciones);
    }

    /// <summary>El diagnóstico con tipo PRINCIPAL de <c>contenido.diagnosticos</c>, o el primero si ninguno lo es.</summary>
    public static DiagnosticoPrincipalDto? DiagnosticoPrincipal(Documento documento)
    {
        if (!documento.Contenido.TryGetValue("diagnosticos", out var valor) || valor is not BsonArray lista)
        {
            return null;
        }

        var objetos = lista.OfType<BsonDocument>().ToList();
        var principal = objetos.FirstOrDefault(d => Texto(d, "tipo") == TiposDiagnostico.Principal) ?? objetos.FirstOrDefault();
        return principal is null ? null : new DiagnosticoPrincipalDto(Texto(principal, "codigoCie10"), Texto(principal, "descripcion"));
    }

    private static string? Texto(BsonDocument documento, string campo) =>
        documento.TryGetValue(campo, out var valor) && valor.IsString ? valor.AsString : null;
}
