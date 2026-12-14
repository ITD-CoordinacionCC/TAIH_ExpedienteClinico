using MongoDB.Driver;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;
using TAIH_ExpedienteClinico.Domain.Catalogos;
using TAIH_ExpedienteClinico.Domain.Entidades;

namespace TAIH_ExpedienteClinico.Infrastructure.Persistencia.Repositorios;

public sealed class DocumentosRepositorio(MongoContexto contexto, SesionMongo sesion)
    : RepositorioBase<Documento>(contexto, sesion, NombresColecciones.Documentos), IDocumentosRepositorio
{
    private static readonly FilterDefinitionBuilder<Documento> F = Builders<Documento>.Filter;

    public async Task<Documento?> ObtenerPorFolioAsync(string folioDocumento, CancellationToken ct) =>
        await Buscar(F.Eq(d => d.FolioDocumento, folioDocumento)).FirstOrDefaultAsync(ct);

    public async Task<Documento?> ObtenerPorOrigenAsync(string moduloOrigen, string folioReferencia, CancellationToken ct) =>
        await Buscar(F.Eq(d => d.ModuloOrigen, moduloOrigen) & F.Eq(d => d.FolioReferencia, folioReferencia)).FirstOrDefaultAsync(ct);

    public Task InsertarAsync(Documento documento, CancellationToken ct) => InsertarDocumentoAsync(documento, ct);

    public Task ReemplazarAsync(Documento documento, CancellationToken ct) =>
        ReemplazarDocumentoAsync(F.Eq(d => d.Id, documento.Id), documento, ct);

    public Task AgregarAddendumAsync(string folioDocumento, Addendum addendum, CancellationToken ct) =>
        ActualizarUnoAsync(F.Eq(d => d.FolioDocumento, folioDocumento), Builders<Documento>.Update.Push(d => d.Addenda, addendum), ct);
}

public sealed class DocumentosLectura(MongoContexto contexto) : IDocumentosLectura
{
    private const int MaximoPorPaciente = 1000;
    private static readonly FilterDefinitionBuilder<Documento> F = Builders<Documento>.Filter;
    private readonly IMongoCollection<Documento> _coleccion = contexto.ColeccionLectura<Documento>(NombresColecciones.Documentos);

    public async Task<Documento?> ObtenerPorFolioAsync(string folioDocumento, CancellationToken ct) =>
        await _coleccion.Find(F.Eq(d => d.FolioDocumento, folioDocumento)).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<Documento>> ListarPorPacienteAsync(
        string pacienteUuid, string? tipoDocumento, string? desde, string? categoria, CancellationToken ct)
    {
        var filtro = F.Eq(d => d.PacienteUuid, pacienteUuid);
        if (tipoDocumento is not null)
        {
            filtro &= F.Eq(d => d.TipoDocumento, tipoDocumento);
        }

        if (categoria is not null)
        {
            filtro &= F.Eq(d => d.Categoria, categoria);
        }

        if (desde is not null)
        {
            filtro &= F.Gte(d => d.FechaHora, desde) | F.Gte(d => d.FechaDocumento, desde);
        }

        var lista = await _coleccion.Find(filtro).Limit(MaximoPorPaciente).ToListAsync(ct);

        // Clínicos ordenan por fechaHora y adjuntos por fechaDocumento: se ordena en memoria por la fecha efectiva.
        return lista.OrderByDescending(d => d.FechaOrden, StringComparer.Ordinal).ThenByDescending(d => d.FolioDocumento).ToList();
    }

    public async Task<Documento?> UltimoClinicoAsync(string pacienteUuid, CancellationToken ct) =>
        await _coleccion
            .Find(F.Eq(d => d.PacienteUuid, pacienteUuid)
                  & F.Eq(d => d.Categoria, CategoriasDocumento.Clinico)
                  & F.Ne(d => d.Estado, EstadosDocumento.Borrador))
            .SortByDescending(d => d.FechaHora)
            .FirstOrDefaultAsync(ct);
}
