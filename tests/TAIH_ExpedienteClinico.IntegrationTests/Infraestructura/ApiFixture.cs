using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using EphemeralMongo;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace TAIH_ExpedienteClinico.IntegrationTests.Infraestructura;

/// <summary>
/// Levanta un mongod real (replica set de un nodo, con transacciones) y la API completa en memoria.
/// No necesita Docker: EphemeralMongo descarga los binarios de MongoDB la primera vez.
/// La autenticación usa el modo de pruebas locales (14.3): tokens RS256 firmados con un par RSA creado al vuelo;
/// la API solo recibe la llave pública. Seguridad apunta a una dirección sin servicio: un token con otro <c>kid</c>
/// se valida contra Seguridad, que no responde, y termina en 401.
/// </summary>
public sealed class ApiFixture : IAsyncLifetime
{
    /// <summary>Puerto 9 (discard): nada escucha ahí, la descarga del JWKS falla de inmediato.</summary>
    public const string UrlSeguridadSinServicio = "http://127.0.0.1:9";
    public const string PacienteDemo = "a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d";
    public const string MedicoDemo = "b2c3d4e5-f6a7-4b8c-9d0e-1f2a3b4c5d6e";

    private IMongoRunner? _mongo;
    private WebApplicationFactory<Program>? _fabrica;

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public GeneradorTokensPrueba Tokens { get; } = new();

    public string DirectorioRespaldos { get; } = Path.Combine(Path.GetTempPath(), "exp-respaldos-" + Guid.NewGuid().ToString("N")[..8]);

    public WebApplicationFactory<Program> Fabrica => _fabrica ?? throw new InvalidOperationException("Fixture sin inicializar.");

    public async Task InitializeAsync()
    {
        _mongo = await MongoRunner.RunAsync(new MongoRunnerOptions
        {
            UseSingleNodeReplicaSet = true,
            // MongoDB 8 no arranca en algunos Windows 10 (falta un punto de entrada del runtime); 7 funciona en todos.
            Version = MongoVersion.V7,
            AdditionalArguments = ["--quiet"],
            ConnectionTimeout = TimeSpan.FromSeconds(60),
            ReplicaSetSetupTimeout = TimeSpan.FromSeconds(30)
        });

        // Variables de entorno: se leen al arrancar Program, antes que cualquier otra configuración de la fábrica.
        Variable("MONGO_CONNECTION_STRING", _mongo.ConnectionString);
        Variable("Mongo__Database", "exp_pruebas_" + Guid.NewGuid().ToString("N")[..8]);
        Variable("Respaldos__Directorio", DirectorioRespaldos);
        Variable("Seguridad__Proteccion__PeticionesPorMinutoPorIp", "100000");
        Variable("Seguridad__Url", UrlSeguridadSinServicio);
        Variable("Autenticacion__ModoPruebas", "true");
        Variable("Autenticacion__PruebasLocales__LlavePublicaPem", Tokens.LlavePublicaPem);

        _fabrica = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.UseEnvironment("Development"));
        _ = _fabrica.Server; // fuerza el arranque (índices, catálogo y datos demo)
    }

    public async Task DisposeAsync()
    {
        if (_fabrica is not null)
        {
            await _fabrica.DisposeAsync();
        }

        _mongo?.Dispose();
        Tokens.Dispose();
        if (Directory.Exists(DirectorioRespaldos))
        {
            Directory.Delete(DirectorioRespaldos, recursive: true);
        }
    }

    /// <summary>Cliente con token de servicio de un módulo (<c>rol=SERVICIO</c>, sin personalUuid).</summary>
    public HttpClient Servicio(string modulo) => Cliente("SERVICIO", modulo, null);

    /// <summary>Cliente con token de usuario de Expediente.</summary>
    public HttpClient Usuario(string rol, string personalUuid) => Cliente(rol, "EXP", personalUuid);

    public HttpClient SinToken() => Fabrica.CreateClient();

    public HttpClient Cliente(string rol, string modulo, string? personalUuid) =>
        ConToken(Tokens.Emitir([rol], [modulo], personalUuid));

    public HttpClient ConToken(string token)
    {
        var cliente = Fabrica.CreateClient();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return cliente;
    }

    /// <summary>Envuelve atributos en el formato del contrato.</summary>
    public static JsonContent Cuerpo(string tipo, object atributos) =>
        JsonContent.Create(new { data = new { type = tipo, attributes = atributos } }, options: Json);

    public static async Task<JsonNode> LeerAsync(HttpResponseMessage respuesta) =>
        JsonNode.Parse(await respuesta.Content.ReadAsStringAsync()) ?? throw new InvalidOperationException("Respuesta vacía.");

    public static async Task<string> CodigoErrorAsync(HttpResponseMessage respuesta) =>
        (await LeerAsync(respuesta))["errors"]![0]!["code"]!.GetValue<string>();

    public static void Variable(string nombre, string valor) => Environment.SetEnvironmentVariable(nombre, valor);
}

[CollectionDefinition(Nombre)]
public sealed class ColeccionApi : ICollectionFixture<ApiFixture>
{
    public const string Nombre = "api";
}
