using System.Text.RegularExpressions;
using MongoDB.Bson;
using MongoDB.Driver;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;
using TAIH_ExpedienteClinico.Domain.Entidades;
using TAIH_ExpedienteClinico.Domain.Reglas;

namespace TAIH_ExpedienteClinico.Infrastructure.Persistencia.Repositorios;

public sealed class MedicionesRepositorio(MongoContexto contexto, SesionMongo sesion)
    : RepositorioBase<Medicion>(contexto, sesion, NombresColecciones.Mediciones), IMedicionesRepositorio
{
    public Task InsertarAsync(Medicion medicion, CancellationToken ct) => InsertarDocumentoAsync(medicion, ct);
}

public sealed class MedicionesLectura(MongoContexto contexto) : IMedicionesLectura
{
    private static readonly FilterDefinitionBuilder<Medicion> F = Builders<Medicion>.Filter;
    private readonly IMongoCollection<Medicion> _coleccion = contexto.ColeccionLectura<Medicion>(NombresColecciones.Mediciones);

    public async Task<Medicion?> UltimaConPesoAsync(string pacienteUuid, CancellationToken ct) =>
        await _coleccion.Find(F.Eq(m => m.PacienteUuid, pacienteUuid) & F.Ne(m => m.PesoKg, null))
            .SortByDescending(m => m.FechaHora).FirstOrDefaultAsync(ct);

    public async Task<Medicion?> UltimaConTallaAsync(string pacienteUuid, CancellationToken ct) =>
        await _coleccion.Find(F.Eq(m => m.PacienteUuid, pacienteUuid) & F.Ne(m => m.TallaCm, null))
            .SortByDescending(m => m.FechaHora).FirstOrDefaultAsync(ct);
}

public sealed class AlergiasRepositorio(MongoContexto contexto, SesionMongo sesion)
    : RepositorioBase<Alergia>(contexto, sesion, NombresColecciones.Alergias), IAlergiasRepositorio
{
    private static readonly FilterDefinitionBuilder<Alergia> F = Builders<Alergia>.Filter;

    public async Task<Alergia?> ObtenerPorIdAsync(ObjectId id, CancellationToken ct) =>
        await Buscar(F.Eq(a => a.Id, id)).FirstOrDefaultAsync(ct);

    public async Task<Alergia?> ObtenerPorSustanciaAsync(string pacienteUuid, string sustanciaNormalizada, CancellationToken ct) =>
        await Buscar(F.Eq(a => a.PacienteUuid, pacienteUuid) & F.Eq(a => a.SustanciaNormalizada, sustanciaNormalizada)).FirstOrDefaultAsync(ct);

    public Task InsertarAsync(Alergia alergia, CancellationToken ct) => InsertarDocumentoAsync(alergia, ct);

    public Task ReemplazarAsync(Alergia alergia, CancellationToken ct) => ReemplazarDocumentoAsync(F.Eq(a => a.Id, alergia.Id), alergia, ct);
}

public sealed class AlergiasLectura(MongoContexto contexto) : IAlergiasLectura
{
    private static readonly FilterDefinitionBuilder<Alergia> F = Builders<Alergia>.Filter;
    private readonly IMongoCollection<Alergia> _coleccion = contexto.ColeccionLectura<Alergia>(NombresColecciones.Alergias);

    public async Task<IReadOnlyList<Alergia>> ListarAsync(string pacienteUuid, bool soloActivas, CancellationToken ct)
    {
        var filtro = F.Eq(a => a.PacienteUuid, pacienteUuid);
        if (soloActivas)
        {
            filtro &= F.Eq(a => a.Activa, true);
        }

        return await _coleccion.Find(filtro).SortBy(a => a.Sustancia).ToListAsync(ct);
    }
}

public sealed class DiagnosticosRepositorio(MongoContexto contexto, SesionMongo sesion)
    : RepositorioBase<Diagnostico>(contexto, sesion, NombresColecciones.Diagnosticos), IDiagnosticosRepositorio
{
    private static readonly FilterDefinitionBuilder<Diagnostico> F = Builders<Diagnostico>.Filter;

    public async Task<Diagnostico?> ObtenerPorCodigoAsync(string pacienteUuid, string codigoCie10, CancellationToken ct) =>
        await Buscar(F.Eq(d => d.PacienteUuid, pacienteUuid) & F.Eq(d => d.CodigoCie10, codigoCie10))
            .FirstOrDefaultAsync(ct);

    public async Task<Diagnostico?> ObtenerSinCodigoAsync(string pacienteUuid, string descripcionNormalizada, CancellationToken ct) =>
        await Buscar(F.Eq(d => d.PacienteUuid, pacienteUuid) & F.Eq(d => d.CodigoCie10, null)
                      & F.Eq(d => d.DescripcionNormalizada, descripcionNormalizada))
            .FirstOrDefaultAsync(ct);

    public async Task<Diagnostico?> ObtenerPorIdAsync(string pacienteUuid, string diagnosticoId, CancellationToken ct) =>
        ObjectId.TryParse(diagnosticoId, out var id)
            ? await Buscar(F.Eq(d => d.PacienteUuid, pacienteUuid) & F.Eq(d => d.Id, id)).FirstOrDefaultAsync(ct)
            : null;

    public Task InsertarAsync(Diagnostico diagnostico, CancellationToken ct) => InsertarDocumentoAsync(diagnostico, ct);

    public Task ReemplazarAsync(Diagnostico diagnostico, CancellationToken ct) =>
        ReemplazarDocumentoAsync(F.Eq(d => d.Id, diagnostico.Id), diagnostico, ct);
}

public sealed class DiagnosticosLectura(MongoContexto contexto) : IDiagnosticosLectura
{
    private static readonly FilterDefinitionBuilder<Diagnostico> F = Builders<Diagnostico>.Filter;
    private readonly IMongoCollection<Diagnostico> _coleccion = contexto.ColeccionLectura<Diagnostico>(NombresColecciones.Diagnosticos);

    public async Task<IReadOnlyList<Diagnostico>> ListarAsync(string pacienteUuid, CancellationToken ct) =>
        await _coleccion.Find(F.Eq(d => d.PacienteUuid, pacienteUuid)).SortByDescending(d => d.Fecha).ToListAsync(ct);

    public async Task<IReadOnlyList<Diagnostico>> ListarCronicosAsync(string pacienteUuid, CancellationToken ct) =>
        await _coleccion.Find(F.Eq(d => d.PacienteUuid, pacienteUuid) & F.Eq(d => d.Cronico, true))
            .SortBy(d => d.Descripcion).ToListAsync(ct);

    public async Task<IReadOnlyList<Diagnostico>> ListarVigentesAsync(string pacienteUuid, CancellationToken ct) =>
        await _coleccion.Find(F.Eq(d => d.PacienteUuid, pacienteUuid) & F.Eq(d => d.Vigente, true))
            .SortByDescending(d => d.Fecha).ToListAsync(ct);
}

public sealed class CatalogoCie10Lectura(MongoContexto contexto) : ICatalogoCie10Lectura
{
    private static readonly FilterDefinitionBuilder<CatalogoCie10> F = Builders<CatalogoCie10>.Filter;
    private readonly IMongoCollection<CatalogoCie10> _coleccion = contexto.ColeccionLectura<CatalogoCie10>(NombresColecciones.CatalogoCie10);

    public async Task<CatalogoCie10?> ObtenerAsync(string codigo, CancellationToken ct) =>
        await _coleccion.Find(F.Eq(c => c.Codigo, codigo) & F.Eq(c => c.Activo, true)).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<CatalogoCie10>> BuscarAsync(string texto, int limite, CancellationToken ct)
    {
        var escapado = Regex.Escape(TextoNormalizado.SinAcentos(texto));
        var filtro = F.Eq(c => c.Activo, true)
                     & (F.Regex(c => c.Codigo, new BsonRegularExpression($"^{escapado}", "i"))
                        | F.Regex(c => c.Descripcion, new BsonRegularExpression(SinImportarAcentos(escapado), "i")));
        return await _coleccion.Find(filtro).SortBy(c => c.Codigo).Limit(limite).ToListAsync(ct);
    }

    /// <summary>Convierte cada vocal (y la n) en una clase que acepta su versión acentuada.</summary>
    public static string SinImportarAcentos(string patron)
    {
        var equivalencias = new Dictionary<char, string>
        {
            ['a'] = "[aá]", ['e'] = "[eé]", ['i'] = "[ií]", ['o'] = "[oó]", ['u'] = "[uúü]", ['n'] = "[nñ]"
        };
        return string.Concat(patron.Select(c => equivalencias.TryGetValue(char.ToLowerInvariant(c), out var clase) ? clase : c.ToString()));
    }
}
