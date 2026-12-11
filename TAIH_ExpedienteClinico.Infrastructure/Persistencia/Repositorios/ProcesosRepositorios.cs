using MongoDB.Bson;
using MongoDB.Driver;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;
using TAIH_ExpedienteClinico.Domain.Catalogos;
using TAIH_ExpedienteClinico.Domain.Entidades;

namespace TAIH_ExpedienteClinico.Infrastructure.Persistencia.Repositorios;

public sealed class SolicitudesAddendumRepositorio(MongoContexto contexto, SesionMongo sesion)
    : RepositorioBase<SolicitudAddendum>(contexto, sesion, NombresColecciones.SolicitudesAddendum), ISolicitudesAddendumRepositorio
{
    private static readonly FilterDefinitionBuilder<SolicitudAddendum> F = Builders<SolicitudAddendum>.Filter;

    public async Task<SolicitudAddendum?> ObtenerAsync(ObjectId id, CancellationToken ct) =>
        await Buscar(F.Eq(s => s.Id, id)).FirstOrDefaultAsync(ct);

    public async Task<bool> ExisteAbiertaAsync(string folioDocumento, string solicitadaPorPersonalUuid, CancellationToken ct) =>
        await Buscar(F.Eq(s => s.FolioDocumento, folioDocumento)
                     & F.Eq(s => s.SolicitadaPorPersonalUuid, solicitadaPorPersonalUuid)
                     & F.In(s => s.Estado, [EstadosSolicitudAddendum.Pendiente, EstadosSolicitudAddendum.Autorizada]))
            .AnyAsync(ct);

    public Task InsertarAsync(SolicitudAddendum solicitud, CancellationToken ct) => InsertarDocumentoAsync(solicitud, ct);

    public Task ReemplazarAsync(SolicitudAddendum solicitud, CancellationToken ct) =>
        ReemplazarDocumentoAsync(F.Eq(s => s.Id, solicitud.Id), solicitud, ct);
}

public sealed class SolicitudesAddendumLectura(MongoContexto contexto) : ISolicitudesAddendumLectura
{
    private static readonly FilterDefinitionBuilder<SolicitudAddendum> F = Builders<SolicitudAddendum>.Filter;
    private readonly IMongoCollection<SolicitudAddendum> _coleccion =
        contexto.ColeccionLectura<SolicitudAddendum>(NombresColecciones.SolicitudesAddendum);

    public async Task<IReadOnlyList<SolicitudAddendum>> ListarAsync(string? estado, string? solicitadaPorPersonalUuid, CancellationToken ct)
    {
        var filtro = F.Empty;
        if (estado is not null)
        {
            filtro &= F.Eq(s => s.Estado, estado);
        }

        if (solicitadaPorPersonalUuid is not null)
        {
            filtro &= F.Eq(s => s.SolicitadaPorPersonalUuid, solicitadaPorPersonalUuid);
        }

        return await _coleccion.Find(filtro).SortByDescending(s => s.CreadoEn).Limit(500).ToListAsync(ct);
    }
}

public sealed class AccesosEmergenciaRepositorio(MongoContexto contexto, SesionMongo sesion)
    : RepositorioBase<AccesoEmergencia>(contexto, sesion, NombresColecciones.AccesosEmergencia), IAccesosEmergenciaRepositorio
{
    private static readonly FilterDefinitionBuilder<AccesoEmergencia> F = Builders<AccesoEmergencia>.Filter;

    public async Task<AccesoEmergencia?> ObtenerAsync(ObjectId id, CancellationToken ct) =>
        await Buscar(F.Eq(a => a.Id, id)).FirstOrDefaultAsync(ct);

    public async Task<bool> TieneVigenteAsync(string pacienteUuid, string personalUuid, DateTime ahoraUtc, CancellationToken ct) =>
        await Buscar(F.Eq(a => a.PacienteUuid, pacienteUuid)
                     & F.Eq(a => a.SolicitanteIdentidad.PersonalUuid, personalUuid)
                     & F.Gt(a => a.ExpiraEn, ahoraUtc))
            .AnyAsync(ct);

    public Task InsertarAsync(AccesoEmergencia acceso, CancellationToken ct) => InsertarDocumentoAsync(acceso, ct);

    public Task ReemplazarAsync(AccesoEmergencia acceso, CancellationToken ct) =>
        ReemplazarDocumentoAsync(F.Eq(a => a.Id, acceso.Id), acceso, ct);
}

public sealed class AccesosEmergenciaLectura(MongoContexto contexto) : IAccesosEmergenciaLectura
{
    private readonly IMongoCollection<AccesoEmergencia> _coleccion =
        contexto.ColeccionLectura<AccesoEmergencia>(NombresColecciones.AccesosEmergencia);

    public async Task<IReadOnlyList<AccesoEmergencia>> ListarAsync(string? estadoRevision, CancellationToken ct)
    {
        var filtro = estadoRevision is null
            ? Builders<AccesoEmergencia>.Filter.Empty
            : Builders<AccesoEmergencia>.Filter.Eq(a => a.EstadoRevision, estadoRevision);
        return await _coleccion.Find(filtro).SortByDescending(a => a.Inicio).Limit(500).ToListAsync(ct);
    }
}

public sealed class SolicitudesInstanciaRepositorio(MongoContexto contexto, SesionMongo sesion)
    : RepositorioBase<SolicitudInstancia>(contexto, sesion, NombresColecciones.SolicitudesInstancia), ISolicitudesInstanciaRepositorio
{
    private static readonly FilterDefinitionBuilder<SolicitudInstancia> F = Builders<SolicitudInstancia>.Filter;

    public async Task<SolicitudInstancia?> ObtenerAsync(ObjectId id, CancellationToken ct) =>
        await Buscar(F.Eq(s => s.Id, id)).FirstOrDefaultAsync(ct);

    public Task InsertarAsync(SolicitudInstancia solicitud, CancellationToken ct) => InsertarDocumentoAsync(solicitud, ct);

    public Task ReemplazarAsync(SolicitudInstancia solicitud, CancellationToken ct) =>
        ReemplazarDocumentoAsync(F.Eq(s => s.Id, solicitud.Id), solicitud, ct);
}

public sealed class SolicitudesInstanciaLectura(MongoContexto contexto) : ISolicitudesInstanciaLectura
{
    private readonly IMongoCollection<SolicitudInstancia> _coleccion =
        contexto.ColeccionLectura<SolicitudInstancia>(NombresColecciones.SolicitudesInstancia);

    public async Task<IReadOnlyList<SolicitudInstancia>> ListarAsync(string? estado, CancellationToken ct)
    {
        var filtro = estado is null
            ? Builders<SolicitudInstancia>.Filter.Empty
            : Builders<SolicitudInstancia>.Filter.Eq(s => s.Estado, estado);
        return await _coleccion.Find(filtro).SortByDescending(s => s.CreadoEn).Limit(500).ToListAsync(ct);
    }
}

public sealed class DepuracionesRepositorio(MongoContexto contexto, SesionMongo sesion)
    : RepositorioBase<Depuracion>(contexto, sesion, NombresColecciones.Depuraciones), IDepuracionesRepositorio
{
    public Task InsertarAsync(Depuracion depuracion, CancellationToken ct) => InsertarDocumentoAsync(depuracion, ct);
}

public sealed class RespaldosRepositorio(MongoContexto contexto, SesionMongo sesion)
    : RepositorioBase<Respaldo>(contexto, sesion, NombresColecciones.Respaldos), IRespaldosRepositorio
{
    private static readonly FilterDefinitionBuilder<Respaldo> F = Builders<Respaldo>.Filter;

    public async Task<Respaldo?> ObtenerAsync(ObjectId id, CancellationToken ct) => await Buscar(F.Eq(r => r.Id, id)).FirstOrDefaultAsync(ct);

    public Task InsertarAsync(Respaldo respaldo, CancellationToken ct) => InsertarDocumentoAsync(respaldo, ct);

    public Task ReemplazarAsync(Respaldo respaldo, CancellationToken ct) => ReemplazarDocumentoAsync(F.Eq(r => r.Id, respaldo.Id), respaldo, ct);
}

public sealed class RespaldosLectura(MongoContexto contexto) : IRespaldosLectura
{
    private readonly IMongoCollection<Respaldo> _coleccion = contexto.ColeccionLectura<Respaldo>(NombresColecciones.Respaldos);

    public async Task<IReadOnlyList<Respaldo>> ListarAsync(int limite, CancellationToken ct) =>
        await _coleccion.Find(Builders<Respaldo>.Filter.Empty).SortByDescending(r => r.Fecha).Limit(limite).ToListAsync(ct);
}
