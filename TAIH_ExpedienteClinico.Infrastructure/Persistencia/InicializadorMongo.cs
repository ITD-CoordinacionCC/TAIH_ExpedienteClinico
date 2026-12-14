using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;
using TAIH_ExpedienteClinico.Domain.Catalogos;
using TAIH_ExpedienteClinico.Domain.Entidades;

namespace TAIH_ExpedienteClinico.Infrastructure.Persistencia;

/// <summary>Crea los índices de CLAUDE.md 4, carga el catálogo CIE-10 y, en desarrollo, los datos de ejemplo (sección 11).</summary>
public sealed class InicializadorMongo(MongoContexto contexto, IOptions<MongoOpciones> opciones, IReloj reloj, ILogger<InicializadorMongo> logger)
{
    public const string PacienteDemoUuid = "a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d";
    public const string MedicoDemoUuid = "b2c3d4e5-f6a7-4b8c-9d0e-1f2a3b4c5d6e";

    public async Task InicializarAsync(CancellationToken ct)
    {
        await CrearIndicesAsync(ct);
        await SembrarCatalogoAsync(ct);
        if (opciones.Value.SembrarDatosDemo)
        {
            await SembrarDemoAsync(ct);
        }
    }

    public async Task CrearIndicesAsync(CancellationToken ct)
    {
        var db = contexto.Escritura;
        var coleccionPacientes = db.GetCollection<Paciente>(NombresColecciones.Pacientes);
        await QuitarIndiceCurpAnteriorAsync(coleccionPacientes, ct);

        await CrearAsync(coleccionPacientes, ct,
            Unico(Builders<Paciente>.IndexKeys.Ascending(p => p.PacienteUuid)),
            Unico(Builders<Paciente>.IndexKeys.Ascending(p => p.NumeroExpediente)),
            // 15.5: único solo cuando curp es texto; los pacientes no identificados tienen curp = null.
            new CreateIndexModel<Paciente>(Builders<Paciente>.IndexKeys.Ascending(p => p.Curp), new CreateIndexOptions<Paciente>
            {
                Name = IndiceCurp,
                Unique = true,
                PartialFilterExpression = Builders<Paciente>.Filter.Type(p => p.Curp, BsonType.String)
            }),
            Unico(Builders<Paciente>.IndexKeys.Ascending(p => p.Origen.ModuloOrigen).Ascending(p => p.Origen.FolioReferencia)),
            Normal(Builders<Paciente>.IndexKeys.Ascending(p => p.NombreBusqueda)),
            Normal(Builders<Paciente>.IndexKeys.Ascending(p => p.EstadoExpediente).Ascending(p => p.UltimaActividad)),
            Normal(Builders<Paciente>.IndexKeys.Ascending(p => p.Derechohabiencia!.NumeroAfiliacion)),
            Normal(Builders<Paciente>.IndexKeys.Ascending(p => p.CreadoEn)));

        await CrearAsync(db.GetCollection<Medicion>(NombresColecciones.Mediciones), ct,
            Normal(Builders<Medicion>.IndexKeys.Ascending(m => m.PacienteUuid).Descending(m => m.FechaHora)));

        await CrearAsync(db.GetCollection<Alergia>(NombresColecciones.Alergias), ct,
            Normal(Builders<Alergia>.IndexKeys.Ascending(a => a.PacienteUuid).Ascending(a => a.Activa)),
            Unico(Builders<Alergia>.IndexKeys.Ascending(a => a.PacienteUuid).Ascending(a => a.SustanciaNormalizada)));

        await CrearAsync(db.GetCollection<Diagnostico>(NombresColecciones.Diagnosticos), ct,
            Normal(Builders<Diagnostico>.IndexKeys.Ascending(d => d.PacienteUuid).Ascending(d => d.Vigente)),
            Normal(Builders<Diagnostico>.IndexKeys.Ascending(d => d.PacienteUuid).Ascending(d => d.Cronico)),
            Normal(Builders<Diagnostico>.IndexKeys.Ascending(d => d.Fecha)),
            Normal(Builders<Diagnostico>.IndexKeys.Ascending(d => d.PacienteUuid).Ascending(d => d.CodigoCie10).Ascending(d => d.DescripcionNormalizada)));

        await CrearAsync(db.GetCollection<Documento>(NombresColecciones.Documentos), ct,
            Unico(Builders<Documento>.IndexKeys.Ascending(d => d.FolioDocumento)),
            Unico(Builders<Documento>.IndexKeys.Ascending(d => d.ModuloOrigen).Ascending(d => d.FolioReferencia)),
            Normal(Builders<Documento>.IndexKeys.Ascending(d => d.PacienteUuid).Descending(d => d.FechaHora)),
            Normal(Builders<Documento>.IndexKeys.Ascending(d => d.PacienteUuid).Ascending(d => d.TipoDocumento).Descending(d => d.FechaHora)),
            Normal(Builders<Documento>.IndexKeys.Ascending(d => d.AutorPersonalUuid)));

        await CrearAsync(db.GetCollection<SolicitudAddendum>(NombresColecciones.SolicitudesAddendum), ct,
            Normal(Builders<SolicitudAddendum>.IndexKeys.Ascending(s => s.FolioDocumento).Ascending(s => s.Estado)),
            Normal(Builders<SolicitudAddendum>.IndexKeys.Ascending(s => s.Estado)));

        await CrearAsync(db.GetCollection<AccesoEmergencia>(NombresColecciones.AccesosEmergencia), ct,
            Normal(Builders<AccesoEmergencia>.IndexKeys.Ascending(a => a.PacienteUuid)
                .Ascending(a => a.SolicitanteIdentidad.PersonalUuid).Ascending(a => a.ExpiraEn)),
            Normal(Builders<AccesoEmergencia>.IndexKeys.Ascending(a => a.EstadoRevision)));

        await CrearAsync(db.GetCollection<SolicitudInstancia>(NombresColecciones.SolicitudesInstancia), ct,
            Unico(Builders<SolicitudInstancia>.IndexKeys.Ascending(s => s.FolioSolicitud)),
            Normal(Builders<SolicitudInstancia>.IndexKeys.Ascending(s => s.PacienteUuid)),
            Normal(Builders<SolicitudInstancia>.IndexKeys.Ascending(s => s.Estado)));

        await CrearAsync(db.GetCollection<Depuracion>(NombresColecciones.Depuraciones), ct,
            Unico(Builders<Depuracion>.IndexKeys.Ascending(d => d.FolioActa)));

        await CrearAsync(db.GetCollection<CatalogoCie10>(NombresColecciones.CatalogoCie10), ct,
            Unico(Builders<CatalogoCie10>.IndexKeys.Ascending(c => c.Codigo)));
    }

    private async Task SembrarCatalogoAsync(CancellationToken ct)
    {
        await using var flujo = typeof(InicializadorMongo).Assembly
            .GetManifestResourceStream("TAIH_ExpedienteClinico.Infrastructure.Persistencia.Semillas.cie10.json")
            ?? throw new InvalidOperationException("No se encontró la semilla cie10.json.");
        var codigos = await JsonSerializer.DeserializeAsync<List<CodigoSemilla>>(flujo, new JsonSerializerOptions(JsonSerializerDefaults.Web), ct) ?? [];

        var coleccion = contexto.ColeccionEscritura<CatalogoCie10>(NombresColecciones.CatalogoCie10);
        var operaciones = codigos.Select(c => new UpdateOneModel<CatalogoCie10>(
            Builders<CatalogoCie10>.Filter.Eq(x => x.Id, c.Codigo),
            Builders<CatalogoCie10>.Update
                .SetOnInsert(x => x.Codigo, c.Codigo)
                .SetOnInsert(x => x.Descripcion, c.Descripcion)
                .SetOnInsert(x => x.Activo, true))
        { IsUpsert = true }).ToList();

        if (operaciones.Count > 0)
        {
            await coleccion.BulkWriteAsync(operaciones, cancellationToken: ct);
        }

        logger.LogInformation("Catálogo CIE-10 verificado ({Total} códigos semilla).", operaciones.Count);
    }

    private async Task SembrarDemoAsync(CancellationToken ct)
    {
        var pacientes = contexto.ColeccionEscritura<Paciente>(NombresColecciones.Pacientes);
        if (await pacientes.Find(p => p.PacienteUuid == PacienteDemoUuid).AnyAsync(ct))
        {
            return;
        }

        var ahora = reloj.AhoraUtc;
        var paciente = new Paciente
        {
            PacienteUuid = PacienteDemoUuid,
            NumeroExpediente = "EXP-2026-000001",
            Nombre = "María",
            ApellidoPaterno = "López",
            ApellidoMaterno = "Hernández",
            Curp = "LOHM900101MDGPRR01",
            FechaNacimiento = "1990-01-01",
            Sexo = Sexos.Femenino,
            GrupoSanguineo = GruposSanguineos.O,
            Rh = FactoresRh.Positivo,
            Contacto = new Contacto { Telefono = "6181234567" },
            PersonaResponsable = new PersonaResponsable { Nombre = "Juan López", Parentesco = "Esposo", Telefono = "6187654321" },
            EstadoExpediente = EstadosExpediente.Activo,
            DerechohabienciaValidada = true,
            Origen = new OrigenRegistro { ModuloOrigen = Modulos.Registro, FolioReferencia = "EXP-UI-DEMO000001" },
            UltimaActividad = ahora,
            CreadoEn = ahora,
            CreadoPorPersonalUuid = MedicoDemoUuid,
            ActualizadoEn = ahora
        };
        paciente.ActualizarNombreBusqueda();
        await pacientes.InsertOneAsync(paciente, cancellationToken: ct);

        // El contador de expedientes debe empezar después del folio sembrado.
        await contexto.ColeccionEscritura<Contador>(NombresColecciones.Contadores).UpdateOneAsync(
            c => c.Id == $"expediente-{reloj.HoyLocal.Year}",
            Builders<Contador>.Update.Max(c => c.Valor, 1),
            new UpdateOptions { IsUpsert = true }, ct);

        await contexto.ColeccionEscritura<Alergia>(NombresColecciones.Alergias).InsertOneAsync(new Alergia
        {
            PacienteUuid = PacienteDemoUuid,
            Sustancia = "Penicilina",
            SustanciaNormalizada = "penicilina",
            Reaccion = "Urticaria",
            Gravedad = GravedadesAlergia.Grave,
            Activa = true,
            RegistradaPorPersonalUuid = MedicoDemoUuid,
            CreadoEn = ahora,
            ActualizadoEn = ahora
        }, cancellationToken: ct);

        await contexto.ColeccionEscritura<Diagnostico>(NombresColecciones.Diagnosticos).InsertOneAsync(new Diagnostico
        {
            PacienteUuid = PacienteDemoUuid,
            CodigoCie10 = "E11",
            Descripcion = "Diabetes mellitus tipo 2",
            DescripcionNormalizada = "DIABETES MELLITUS TIPO 2",
            Cronico = true,
            Vigente = false,
            Fecha = "2026-01-15",
            CreadoEn = ahora
        }, cancellationToken: ct);

        await contexto.ColeccionEscritura<Medicion>(NombresColecciones.Mediciones).InsertOneAsync(new Medicion
        {
            PacienteUuid = PacienteDemoUuid,
            FechaHora = "2026-12-07T08:00:00",
            PesoKg = 72.5,
            TallaCm = 165,
            SignosVitales = new BsonDocument { ["pesoKg"] = 72.5, ["tallaCm"] = 165 },
            FolioDocumento = "SEMILLA",
            ModuloOrigen = Modulos.Expediente,
            CreadoEn = ahora
        }, cancellationToken: ct);

        logger.LogInformation("Datos de ejemplo sembrados: paciente {PacienteUuid}.", PacienteDemoUuid);
    }

    public const string IndiceCurp = "curp_unico_parcial";
    private const string IndiceCurpAnterior = "Curp_1";

    /// <summary>Las bases creadas antes de 15.5 tienen un índice único de curp que no es parcial: se reemplaza.</summary>
    private async Task QuitarIndiceCurpAnteriorAsync(IMongoCollection<Paciente> coleccion, CancellationToken ct)
    {
        using var cursor = await coleccion.Indexes.ListAsync(ct);
        var indices = await cursor.ToListAsync(ct);
        if (indices.Any(i => i["name"] == IndiceCurpAnterior))
        {
            await coleccion.Indexes.DropOneAsync(IndiceCurpAnterior, ct);
            logger.LogInformation("Se reemplazó el índice {Anterior} por {Nuevo} (único parcial).", IndiceCurpAnterior, IndiceCurp);
        }
    }

    private static CreateIndexModel<T> Unico<T>(IndexKeysDefinition<T> llaves) => new(llaves, new CreateIndexOptions { Unique = true });

    private static CreateIndexModel<T> Normal<T>(IndexKeysDefinition<T> llaves) => new(llaves);

    private static Task CrearAsync<T>(IMongoCollection<T> coleccion, CancellationToken ct, params CreateIndexModel<T>[] indices) =>
        coleccion.Indexes.CreateManyAsync(indices, ct);

    private sealed record CodigoSemilla(string Codigo, string Descripcion);
}
