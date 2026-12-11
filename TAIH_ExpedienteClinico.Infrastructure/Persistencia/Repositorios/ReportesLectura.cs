using MongoDB.Bson;
using MongoDB.Driver;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;
using TAIH_ExpedienteClinico.Domain.Catalogos;
using TAIH_ExpedienteClinico.Domain.Entidades;

namespace TAIH_ExpedienteClinico.Infrastructure.Persistencia.Repositorios;

/// <summary>Agregaciones de CU-30 sobre la réplica. Solo devuelven conteos, nunca datos de identidad.</summary>
public sealed class ReportesLectura(MongoContexto contexto) : IReportesLectura
{
    private readonly IMongoCollection<Paciente> _pacientes = contexto.ColeccionLectura<Paciente>(NombresColecciones.Pacientes);
    private readonly IMongoCollection<Documento> _documentos = contexto.ColeccionLectura<Documento>(NombresColecciones.Documentos);
    private readonly IMongoCollection<Diagnostico> _diagnosticos = contexto.ColeccionLectura<Diagnostico>(NombresColecciones.Diagnosticos);

    public async Task<IReadOnlyList<ConteoPorClave>> ExpedientesAbiertosPorEstadoAsync(DateTime desdeUtc, DateTime hastaUtc, CancellationToken ct)
    {
        var grupos = await _pacientes.Aggregate()
            .Match(EnPeriodo(desdeUtc, hastaUtc))
            .Group(p => p.EstadoExpediente, g => new { Clave = g.Key, Total = g.LongCount() })
            .SortBy(g => g.Clave)
            .ToListAsync(ct);
        return grupos.Select(g => new ConteoPorClave(g.Clave, null, g.Total)).ToList();
    }

    public async Task<IReadOnlyList<ConteoPorClave>> AtencionesPorServicioAsync(string desde, string hasta, CancellationToken ct)
    {
        var f = Builders<Documento>.Filter;
        var grupos = await _documentos.Aggregate()
            .Match(f.Eq(d => d.Categoria, CategoriasDocumento.Clinico)
                   & f.Ne(d => d.Estado, EstadosDocumento.Borrador)
                   & f.Gte(d => d.FechaHora, desde)
                   & f.Lt(d => d.FechaHora, hasta))
            .Group(d => d.ModuloOrigen, g => new { Clave = g.Key, Total = g.LongCount() })
            .SortByDescending(g => g.Total)
            .ToListAsync(ct);
        return grupos.Select(g => new ConteoPorClave(g.Clave, null, g.Total)).ToList();
    }

    public async Task<IReadOnlyList<ConteoPorClave>> DiagnosticosFrecuentesAsync(string desde, string hasta, int limite, CancellationToken ct)
    {
        var f = Builders<Diagnostico>.Filter;
        var grupos = await _diagnosticos.Aggregate()
            .Match(f.Gte(d => d.Fecha, desde) & f.Lt(d => d.Fecha, hasta))
            .Group(d => d.CodigoCie10, g => new { Clave = g.Key, Descripcion = g.First().Descripcion, Total = g.LongCount() })
            .SortByDescending(g => g.Total)
            .Limit(limite)
            .ToListAsync(ct);
        return grupos.Select(g => new ConteoPorClave(g.Clave ?? "SIN_CODIGO", g.Descripcion, g.Total)).ToList();
    }

    public async Task<IReadOnlyList<ConteoPorClave>> ExpedientesIncompletosAsync(DateTime desdeUtc, DateTime hastaUtc, CancellationToken ct)
    {
        var f = Builders<Paciente>.Filter;
        var periodo = EnPeriodo(desdeUtc, hastaUtc);

        var uuids = await _pacientes.Find(periodo).Project(p => p.PacienteUuid).ToListAsync(ct);
        var conHistoria = uuids.Count == 0
            ? 0
            : (await _documentos.DistinctAsync(
                d => d.PacienteUuid,
                Builders<Documento>.Filter.In(d => d.PacienteUuid, uuids)
                & Builders<Documento>.Filter.Eq(d => d.TipoDocumento, TiposDocumento.HistoriaClinica),
                cancellationToken: ct)).ToList().Count;

        return
        [
            new("SIN_GRUPO_SANGUINEO", "Sin grupo sanguíneo", await _pacientes.CountDocumentsAsync(periodo & f.Eq(p => p.GrupoSanguineo, null), cancellationToken: ct)),
            new("SIN_RH", "Sin factor Rh", await _pacientes.CountDocumentsAsync(periodo & f.Eq(p => p.Rh, null), cancellationToken: ct)),
            new("SIN_CONTACTO", "Sin datos de contacto", await _pacientes.CountDocumentsAsync(periodo & f.Eq(p => p.Contacto, null), cancellationToken: ct)),
            new("DERECHOHABIENCIA_SIN_VALIDAR", "Derechohabiencia pendiente de validar", await _pacientes.CountDocumentsAsync(periodo & f.Eq(p => p.DerechohabienciaValidada, false), cancellationToken: ct)),
            new("SIN_HISTORIA_CLINICA", "Sin historia clínica", uuids.Count - conHistoria)
        ];
    }

    private static FilterDefinition<Paciente> EnPeriodo(DateTime desdeUtc, DateTime hastaUtc) =>
        Builders<Paciente>.Filter.Gte(p => p.CreadoEn, desdeUtc) & Builders<Paciente>.Filter.Lt(p => p.CreadoEn, hastaUtc);
}
