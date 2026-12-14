using System.Text.RegularExpressions;
using MongoDB.Bson;
using MongoDB.Driver;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;
using TAIH_ExpedienteClinico.Domain.Catalogos;
using TAIH_ExpedienteClinico.Domain.Entidades;

namespace TAIH_ExpedienteClinico.Infrastructure.Persistencia.Repositorios;

public sealed class PacientesRepositorio(MongoContexto contexto, SesionMongo sesion)
    : RepositorioBase<Paciente>(contexto, sesion, NombresColecciones.Pacientes), IPacientesRepositorio
{
    private static readonly FilterDefinitionBuilder<Paciente> F = Builders<Paciente>.Filter;
    private static readonly UpdateDefinitionBuilder<Paciente> U = Builders<Paciente>.Update;

    public async Task<Paciente?> ObtenerPorUuidAsync(string pacienteUuid, CancellationToken ct) =>
        await Buscar(F.Eq(p => p.PacienteUuid, pacienteUuid)).FirstOrDefaultAsync(ct);

    public async Task<Paciente?> ObtenerPorOrigenAsync(string moduloOrigen, string folioReferencia, CancellationToken ct) =>
        await Buscar(F.Eq(p => p.Origen.ModuloOrigen, moduloOrigen) & F.Eq(p => p.Origen.FolioReferencia, folioReferencia))
            .FirstOrDefaultAsync(ct);

    public async Task<Paciente?> ObtenerPorCurpAsync(string curp, CancellationToken ct) =>
        await Buscar(F.Eq(p => p.Curp, curp)).FirstOrDefaultAsync(ct);

    public Task InsertarAsync(Paciente paciente, CancellationToken ct) => InsertarDocumentoAsync(paciente, ct);

    public Task ReemplazarAsync(Paciente paciente, CancellationToken ct) =>
        ReemplazarDocumentoAsync(F.Eq(p => p.Id, paciente.Id), paciente, ct);

    public async Task RegistrarActividadAsync(string pacienteUuid, DateTime ahoraUtc, CancellationToken ct)
    {
        await ActualizarUnoAsync(
            F.Eq(p => p.PacienteUuid, pacienteUuid),
            U.Set(p => p.UltimaActividad, ahoraUtc).Set(p => p.ActualizadoEn, ahoraUtc),
            ct);
        await ActualizarUnoAsync(
            F.Eq(p => p.PacienteUuid, pacienteUuid) & F.Eq(p => p.EstadoExpediente, EstadosExpediente.Pasivo),
            U.Set(p => p.EstadoExpediente, EstadosExpediente.Activo),
            ct);
    }

    public Task MarcarFallecidoAsync(string pacienteUuid, string fechaFallecimiento, DateTime ahoraUtc, CancellationToken ct) =>
        ActualizarUnoAsync(
            F.Eq(p => p.PacienteUuid, pacienteUuid),
            U.Set(p => p.Fallecido, true)
                .Set(p => p.FechaFallecimiento, fechaFallecimiento)
                .Set(p => p.UltimaActividad, ahoraUtc)
                .Set(p => p.ActualizadoEn, ahoraUtc),
            ct);

    public async Task<long> MarcarPasivosAsync(IReadOnlyCollection<string> pacientesUuid, DateTime limiteUtc, DateTime ahoraUtc, CancellationToken ct)
    {
        var resultado = await ActualizarVariosAsync(
            F.In(p => p.PacienteUuid, pacientesUuid)
            & F.Eq(p => p.EstadoExpediente, EstadosExpediente.Activo)
            & F.Lt(p => p.UltimaActividad, limiteUtc),
            U.Set(p => p.EstadoExpediente, EstadosExpediente.Pasivo).Set(p => p.ActualizadoEn, ahoraUtc),
            ct);
        return resultado.ModifiedCount;
    }
}

public sealed class PacientesLectura(MongoContexto contexto) : IPacientesLectura
{
    private static readonly FilterDefinitionBuilder<Paciente> F = Builders<Paciente>.Filter;
    private readonly IMongoCollection<Paciente> _coleccion = contexto.ColeccionLectura<Paciente>(NombresColecciones.Pacientes);

    public async Task<Paciente?> ObtenerPorUuidAsync(string pacienteUuid, CancellationToken ct) =>
        await _coleccion.Find(F.Eq(p => p.PacienteUuid, pacienteUuid)).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<Paciente>> BuscarAsync(FiltroPacientes filtro, int limite, CancellationToken ct)
    {
        var condiciones = new List<FilterDefinition<Paciente>>();
        if (filtro.Curp is not null)
        {
            condiciones.Add(F.Eq(p => p.Curp, filtro.Curp));
        }

        if (filtro.NumeroExpediente is not null)
        {
            condiciones.Add(F.Eq(p => p.NumeroExpediente, filtro.NumeroExpediente));
        }

        if (filtro.NumeroAfiliacion is not null)
        {
            condiciones.Add(F.Eq(p => p.Derechohabiencia!.NumeroAfiliacion, filtro.NumeroAfiliacion));
        }

        // Cada palabra debe ser prefijo de alguna palabra del nombre normalizado (sin acentos, mayúsculas).
        condiciones.AddRange(filtro.PalabrasNombre.Select(palabra =>
            F.Regex(p => p.NombreBusqueda, new BsonRegularExpression($"(^| ){Regex.Escape(palabra)}"))));

        return await _coleccion.Find(F.And(condiciones))
            .SortBy(p => p.ApellidoPaterno).ThenBy(p => p.ApellidoMaterno).ThenBy(p => p.Nombre)
            .Limit(limite)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Paciente>> ListarSinActividadAsync(DateTime limiteUtc, IReadOnlyCollection<string> estados, int limite, CancellationToken ct) =>
        await _coleccion.Find(F.In(p => p.EstadoExpediente, estados) & F.Lt(p => p.UltimaActividad, limiteUtc))
            .SortBy(p => p.UltimaActividad)
            .Limit(limite)
            .ToListAsync(ct);
}
