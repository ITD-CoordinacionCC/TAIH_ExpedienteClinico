using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;
using TAIH_ExpedienteClinico.Infrastructure;
using TAIH_ExpedienteClinico.Infrastructure.Integraciones;

namespace TAIH_ExpedienteClinico.UnitTests.Infraestructura;

/// <summary>Clientes de Trabajo Social (TS-A, TS-B): simulados y HTTP contra un servidor falso.</summary>
public sealed class IntegracionesTests
{
    private static ITokenServicioProvider Tokens() => new TokenServicioSimulado();

    private sealed class ServidorFalso(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public HttpRequestMessage? Ultima { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Ultima = request;
            return Task.FromResult(responder(request));
        }
    }

    private static HttpResponseMessage Json(string json, HttpStatusCode estado = HttpStatusCode.OK) =>
        new(estado) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static (DerechohabienciaHttp Cliente, ServidorFalso Servidor) TsA(Func<HttpRequestMessage, HttpResponseMessage> responder)
    {
        var servidor = new ServidorFalso(responder);
        var http = new HttpClient(servidor) { BaseAddress = new Uri("http://localhost:5080/") };
        return (new DerechohabienciaHttp(http, Tokens(), NullLogger<DerechohabienciaHttp>.Instance), servidor);
    }

    private static PersonalHttp TsB(Func<HttpRequestMessage, HttpResponseMessage> responder) =>
        new(new HttpClient(new ServidorFalso(responder)) { BaseAddress = new Uri("http://localhost:5080/") }, Tokens(), NullLogger<PersonalHttp>.Instance);

    [Theory]
    [InlineData("LOHM900101MDGPRR01", EstadoDerechohabiencia.Vigente)]
    [InlineData("VENC900101MDGPRR01", EstadoDerechohabiencia.Vencida)]
    [InlineData("NOEX900101MDGPRR01", EstadoDerechohabiencia.Inexistente)]
    [InlineData("CAID900101MDGPRR01", EstadoDerechohabiencia.NoDisponible)]
    [InlineData(null, EstadoDerechohabiencia.Vigente)]
    // CURP de prueba acordadas con Trabajo Social (13.3).
    [InlineData("VIGE900101HDGRRS01", EstadoDerechohabiencia.Vigente)]
    [InlineData("VENC850505MDGRRS02", EstadoDerechohabiencia.Vencida)]
    [InlineData("NOEX000000HDGRRS00", EstadoDerechohabiencia.Inexistente)]
    public async Task TS_A_simulado_por_prefijo_de_curp(string? curp, EstadoDerechohabiencia esperado) =>
        Assert.Equal(esperado, (await new DerechohabienciaSimulada().ConsultarAsync(curp, "AF-1", CancellationToken.None)).Estado);

    [Fact]
    public async Task TS_A_http_vigente_con_token_de_servicio()
    {
        var (cliente, servidor) = TsA(_ => Json("""
            {"data":{"type":"derechohabiencias","attributes":[{"numeroAfiliacion":"AF-9","curp":"LOHM900101MDGPRR01","tipo":"TITULAR","vigente":true,"vigenteHasta":"2027-12-31","clinicaAdscripcion":"UMF 1"}]}}
            """));

        var consulta = await cliente.ConsultarAsync("LOHM900101MDGPRR01", null, CancellationToken.None);

        Assert.Equal(EstadoDerechohabiencia.Vigente, consulta.Estado);
        Assert.Equal("AF-9", consulta.Datos!.NumeroAfiliacion);
        Assert.Equal("Bearer", servidor.Ultima!.Headers.Authorization!.Scheme);
        Assert.Equal(TokenServicioSimulado.Valor, servidor.Ultima.Headers.Authorization.Parameter);
        Assert.Equal("/api/derechohabiencias", servidor.Ultima.RequestUri!.AbsolutePath);
    }

    [Theory]
    // Forma que publica la API real de Trabajo Social: data es un arreglo de recursos { type, attributes }.
    [InlineData("""{"data":[{"type":"derechohabiencia","attributes":{"numeroAfiliacion":"22222222222","curp":"VENC850505MDGRRS02","tipo":"BENEFICIARIO","vigente":false,"vigenteHasta":"2024-01-01","clinicaAdscripcion":"Clinica Norte"}}]}""", EstadoDerechohabiencia.Vencida)]
    [InlineData("""{"data":[{"type":"derechohabiencia","attributes":{"numeroAfiliacion":"11111111111","curp":"VIGE900101HDGRRS01","tipo":"TITULAR","vigente":true,"vigenteHasta":"2027-12-31","clinicaAdscripcion":"UMF 01"}}]}""", EstadoDerechohabiencia.Vigente)]
    [InlineData("""{"data":[]}""", EstadoDerechohabiencia.Inexistente)]
    public async Task TS_A_http_acepta_la_lista_de_recursos_de_Trabajo_Social(string json, EstadoDerechohabiencia esperado)
    {
        var (cliente, _) = TsA(_ => Json(json));

        var consulta = await cliente.ConsultarAsync("VIGE900101HDGRRS01", null, CancellationToken.None);

        Assert.Equal(esperado, consulta.Estado);
        if (esperado != EstadoDerechohabiencia.Inexistente)
        {
            Assert.False(string.IsNullOrEmpty(consulta.Datos!.NumeroAfiliacion));
        }
    }

    [Fact]
    public async Task TS_A_http_vencida_inexistente_y_caidas()
    {
        Assert.Equal(EstadoDerechohabiencia.Vencida, (await TsA(_ => Json("""{"data":{"attributes":[{"vigente":false}]}}""")).Cliente
            .ConsultarAsync(null, "AF-1", CancellationToken.None)).Estado);
        Assert.Equal(EstadoDerechohabiencia.Inexistente, (await TsA(_ => Json("""{"data":{"attributes":[]}}""")).Cliente
            .ConsultarAsync("X", null, CancellationToken.None)).Estado);
        Assert.Equal(EstadoDerechohabiencia.Inexistente, (await TsA(_ => new HttpResponseMessage(HttpStatusCode.NotFound)).Cliente
            .ConsultarAsync("X", null, CancellationToken.None)).Estado);
        Assert.Equal(EstadoDerechohabiencia.NoDisponible, (await TsA(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError)).Cliente
            .ConsultarAsync("X", null, CancellationToken.None)).Estado);
        Assert.Equal(EstadoDerechohabiencia.NoDisponible, (await TsA(_ => Json("no es json")).Cliente
            .ConsultarAsync("X", null, CancellationToken.None)).Estado);
        Assert.Equal(EstadoDerechohabiencia.NoDisponible, (await TsA(_ => throw new HttpRequestException("caído")).Cliente
            .ConsultarAsync("X", null, CancellationToken.None)).Estado);
    }

    [Fact]
    public async Task TS_B_simulado_y_http()
    {
        Assert.NotNull(await new PersonalSimulado().ObtenerAsync("b2c3d4e5-f6a7-4b8c-9d0e-1f2a3b4c5d6e", CancellationToken.None));
        Assert.Null(await new PersonalSimulado().ObtenerAsync("desconocido", CancellationToken.None));

        var encontrado = await TsB(_ => Json("""{"data":{"type":"personal","attributes":{"personalUuid":"p","nombreCompleto":"Dr. X","puesto":"MEDICO","especialidad":"Cirugía","cedulaProfesional":"1","turno":"MATUTINO","activo":true}}}"""))
            .ObtenerAsync("p", CancellationToken.None);
        Assert.Equal("Dr. X", encontrado!.NombreCompleto);
        Assert.Equal("MEDICO", encontrado.Puesto);
        Assert.Equal("Cirugía", encontrado.Especialidad);
        Assert.Equal("MATUTINO", encontrado.Turno);
        Assert.True(encontrado.Activo);
        Assert.Null(await TsB(_ => new HttpResponseMessage(HttpStatusCode.NotFound)).ObtenerAsync("p", CancellationToken.None));
        Assert.Null(await TsB(_ => throw new TaskCanceledException()).ObtenerAsync("p", CancellationToken.None));
    }

    [Fact]
    public void Modo_por_configuracion_elige_simulado_o_http()
    {
        static ServiceProvider Proveedor(string modo) => new ServiceCollection()
            .AddLogging()
            .AddInfraestructura(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Integraciones:Derechohabiencia:Modo"] = modo,
                ["Integraciones:Derechohabiencia:BaseUrl"] = "http://localhost:5080",
                ["Integraciones:Personal:Modo"] = modo,
                ["Integraciones:Personal:BaseUrl"] = "http://localhost:5080/",
            }).Build())
            .BuildServiceProvider();

        using var http = Proveedor("Http");
        Assert.IsType<DerechohabienciaHttp>(http.GetRequiredService<IDerechohabienciaClient>());
        Assert.IsType<PersonalHttp>(http.GetRequiredService<IPersonalClient>());

        using var simulado = Proveedor("Simulado");
        Assert.IsType<DerechohabienciaSimulada>(simulado.GetRequiredService<IDerechohabienciaClient>());
        Assert.IsType<PersonalSimulado>(simulado.GetRequiredService<IPersonalClient>());
        Assert.IsType<TokenServicioSimulado>(simulado.GetRequiredService<ITokenServicioProvider>());
    }

    private static IConfiguration Configuracion(Dictionary<string, string?> valores) =>
        new ConfigurationBuilder().AddInMemoryCollection(valores).Build();

    [Fact]
    public void Token_de_servicio_de_Seguridad_se_elige_por_configuracion()
    {
        using var proveedor = new ServiceCollection().AddLogging().AddInfraestructura(Configuracion(new()
        {
            ["Integraciones:TokenServicio:Modo"] = "Seguridad",
            ["Seguridad:Url"] = "http://localhost:5089",
            ["Seguridad:ClientSecret"] = "secreto-de-prueba"
        })).BuildServiceProvider();

        Assert.IsType<TokenServicioSeguridad>(proveedor.GetRequiredService<ITokenServicioProvider>());
    }

    [Fact]
    public void Token_de_servicio_de_Seguridad_sin_secreto_detiene_el_arranque()
    {
        var error = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddLogging()
            .AddInfraestructura(Configuracion(new()
            {
                ["Integraciones:TokenServicio:Modo"] = "Seguridad",
                ["Seguridad:Url"] = "http://localhost:5089"
            })));
        Assert.Contains(SeguridadOpciones.VariableClientSecret, error.Message);
    }

    private sealed class FabricaHttp(HttpMessageHandler manejador) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(manejador, disposeHandler: false)
        {
            BaseAddress = new Uri("http://localhost:5089/")
        };
    }

    private sealed class RelojFijo : TimeProvider
    {
        public DateTimeOffset Ahora { get; set; } = new(2026, 12, 10, 15, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Ahora;
    }

    [Fact]
    public async Task Token_de_Seguridad_usa_client_credentials_y_se_guarda_en_cache_hasta_antes_de_expirar()
    {
        var llamadas = 0;
        string? cuerpo = null;
        var servidor = new ServidorFalso(peticion =>
        {
            llamadas++;
            cuerpo = peticion.Content!.ReadAsStringAsync().Result;
            return Json($$"""{"access_token":"tok-{{llamadas}}","token_type":"Bearer","expires_in":3600}""");
        });
        var reloj = new RelojFijo();
        using var proveedor = new TokenServicioSeguridad(new FabricaHttp(servidor),
            Microsoft.Extensions.Options.Options.Create(new SeguridadOpciones { ClientSecret = "s3creto" }), reloj);

        Assert.Equal("tok-1", await proveedor.ObtenerAsync(CancellationToken.None));
        Assert.Equal("tok-1", await proveedor.ObtenerAsync(CancellationToken.None));
        Assert.Equal(1, llamadas);
        Assert.Equal("/connect/token", servidor.Ultima!.RequestUri!.AbsolutePath);
        Assert.Contains("grant_type=client_credentials", cuerpo);
        Assert.Contains("client_id=expediente", cuerpo);

        reloj.Ahora = reloj.Ahora.AddMinutes(59.5); // dentro del margen de un minuto: se renueva
        Assert.Equal("tok-2", await proveedor.ObtenerAsync(CancellationToken.None));
        Assert.Equal(2, llamadas);
    }

    [Fact]
    public async Task Token_de_Seguridad_rechazado_o_vacio_lanza_y_el_cliente_de_TS_queda_no_disponible()
    {
        using var rechazado = new TokenServicioSeguridad(
            new FabricaHttp(new ServidorFalso(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized))),
            Microsoft.Extensions.Options.Options.Create(new SeguridadOpciones()), new RelojFijo());
        await Assert.ThrowsAsync<HttpRequestException>(() => rechazado.ObtenerAsync(CancellationToken.None));

        using var vacio = new TokenServicioSeguridad(new FabricaHttp(new ServidorFalso(_ => Json("null"))),
            Microsoft.Extensions.Options.Options.Create(new SeguridadOpciones()), new RelojFijo());
        await Assert.ThrowsAsync<HttpRequestException>(() => vacio.ObtenerAsync(CancellationToken.None));

        var cliente = new DerechohabienciaHttp(new HttpClient(new ServidorFalso(_ => Json("{}"))) { BaseAddress = new Uri("http://localhost:5080/") },
            rechazado, NullLogger<DerechohabienciaHttp>.Instance);
        Assert.Equal(EstadoDerechohabiencia.NoDisponible, (await cliente.ConsultarAsync("X", null, CancellationToken.None)).Estado);
    }

    [Fact]
    public void Sin_cadena_de_conexion_falla_con_mensaje_claro()
    {
        using var proveedor = new ServiceCollection().AddLogging()
            .AddInfraestructura(new ConfigurationBuilder().Build()).BuildServiceProvider();
        var error = Assert.Throws<InvalidOperationException>(() => proveedor.GetRequiredService<MongoDB.Driver.IMongoClient>());
        Assert.Contains("MONGO_CONNECTION_STRING", error.Message);
    }
}
