using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Tokens;
using TAIH_ExpedienteClinico.Api.Comun;
using TAIH_ExpedienteClinico.IntegrationTests.Infraestructura;

namespace TAIH_ExpedienteClinico.IntegrationTests;

/// <summary>
/// Validación de tokens según Seguridad v1.2 (CLAUDE.md 14.1 a 14.3): solo RS256, emisor <c>hospital-seguridad</c>,
/// audiencia <c>hospital-api</c>, vigencia, rol/módulo (también en lista) y el modo de pruebas locales.
/// </summary>
[Collection(ColeccionApi.Nombre)]
public sealed class SeguridadTokensTests(ApiFixture api)
{
    private const string Busqueda = "/api/pacientes?curp=LOHM900101MDGPRR01";
    private static readonly string Resumen = $"/api/pacientes/{ApiFixture.PacienteDemo}/resumen-clinico";

    private async Task<HttpResponseMessage> ConAsync(string token, string ruta = Busqueda) => await api.ConToken(token).GetAsync(ruta);

    private string Servicio(string modulo = "CE") => api.Tokens.Emitir(["SERVICIO"], [modulo], null);

    private async Task Assert401Async(string token)
    {
        var respuesta = await ConAsync(token);
        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
        Assert.Equal("NO_AUTENTICADO", await ApiFixture.CodigoErrorAsync(respuesta));
    }

    [Fact]
    public async Task Token_RS256_valido_entra() => Assert.Equal(HttpStatusCode.OK, (await ConAsync(Servicio())).StatusCode);

    [Fact]
    public async Task Sin_token_da_401_en_formato_del_contrato()
    {
        var respuesta = await api.SinToken().GetAsync(Busqueda);
        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
        Assert.Equal("NO_AUTENTICADO", await ApiFixture.CodigoErrorAsync(respuesta));
    }

    [Fact]
    public async Task Firma_con_otra_llave_da_401()
    {
        using var otra = RSA.Create(2048);
        var credenciales = new SigningCredentials(new RsaSecurityKey(otra) { KeyId = GeneradorTokensPrueba.Kid }, SecurityAlgorithms.RsaSha256);
        await Assert401Async(api.Tokens.Emitir(["SERVICIO"], ["CE"], null, credenciales: credenciales));
    }

    [Fact]
    public async Task Token_expirado_da_401() =>
        await Assert401Async(api.Tokens.Emitir(["SERVICIO"], ["CE"], null, vigencia: TimeSpan.FromMinutes(-5)));

    [Fact]
    public async Task Emisor_o_audiencia_incorrectos_dan_401()
    {
        await Assert401Async(api.Tokens.Emitir(["SERVICIO"], ["CE"], null, emisor: "hospital-expediente"));
        await Assert401Async(api.Tokens.Emitir(["SERVICIO"], ["CE"], null, audiencia: "otra-api"));
    }

    [Fact]
    public async Task HS256_se_rechaza_aunque_traiga_el_kid_de_pruebas()
    {
        var llave = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(api.Tokens.LlavePublicaPem)) { KeyId = GeneradorTokensPrueba.Kid };
        await Assert401Async(api.Tokens.Emitir(["SERVICIO"], ["CE"], null,
            credenciales: new SigningCredentials(llave, SecurityAlgorithms.HmacSha256)));
    }

    [Fact]
    public async Task Token_sin_firma_alg_none_da_401()
    {
        static string B64(string json) => Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(json));
        var exp = DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds();
        var token = B64($"{{\"alg\":\"none\",\"typ\":\"JWT\",\"kid\":\"{GeneradorTokensPrueba.Kid}\"}}") + "." +
                    B64($"{{\"iss\":\"hospital-seguridad\",\"aud\":\"hospital-api\",\"exp\":{exp},\"sub\":\"x\",\"modulo\":\"CE\",\"rol\":\"SERVICIO\"}}") + ".";
        await Assert401Async(token);
    }

    [Fact]
    public async Task Token_de_otro_kid_se_valida_contra_Seguridad_y_sin_JWKS_da_401() =>
        await Assert401Async(api.Tokens.Emitir(["SERVICIO"], ["CE"], null, credenciales: api.Tokens.Credenciales("llave-de-seguridad")));

    [Fact]
    public async Task Basura_en_el_encabezado_da_401() => await Assert401Async("esto-no-es-un-jwt");

    [Theory]
    [InlineData("EC_MEDICO", "EXP")]   // 14.2: ya no hay equivalencia EC_* = EXP_*
    [InlineData("QX_MEDICO", "EXP")]   // rol de otro módulo
    [InlineData("EXP_MEDICO", "QX")]   // rol EXP_* pero el claim modulo no contiene EXP
    public async Task Rol_o_modulo_incorrecto_da_403(string rol, string modulo)
    {
        var respuesta = await ConAsync(api.Tokens.Emitir([rol], [modulo], ApiFixture.MedicoDemo), Resumen);
        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
        Assert.Equal("SIN_PERMISO", await ApiFixture.CodigoErrorAsync(respuesta));
    }

    [Fact]
    public async Task Rol_y_modulo_en_lista_se_leen_completos()
    {
        // El rol EXP_ no es el primero de la lista: nunca se toma solo el primero.
        var multiple = api.Tokens.Emitir(["QX_MEDICO", "EXP_MEDICO"], ["QX", "EXP"], ApiFixture.MedicoDemo);
        Assert.Equal(HttpStatusCode.OK, (await ConAsync(multiple, Resumen)).StatusCode);

        // Unión de permisos de varios roles EXP_*: Registro busca; ninguno de los dos lee el resumen.
        var registroAdmin = api.Tokens.Emitir(["EXP_REGISTRO", "EXP_ADMIN"], ["EXP"], ApiFixture.MedicoDemo);
        Assert.Equal(HttpStatusCode.OK, (await ConAsync(registroAdmin)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ConAsync(registroAdmin, Resumen)).StatusCode);
    }

    [Fact]
    public async Task Servicio_con_varios_modulos_no_se_acepta()
    {
        var respuesta = await ConAsync(api.Tokens.Emitir(["SERVICIO"], ["CE", "URG"], null));
        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
    }

    [Fact]
    public async Task Libreria_de_Seguridad_pone_cabeceras_y_CORS_solo_para_el_frontend()
    {
        var respuesta = await ConAsync(Servicio());
        Assert.Equal("nosniff", respuesta.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", respuesta.Headers.GetValues("X-Frame-Options").Single());

        async Task<HttpResponseMessage> PreflightAsync(string origen)
        {
            using var peticion = new HttpRequestMessage(HttpMethod.Options, "/api/pacientes");
            peticion.Headers.Add("Origin", origen);
            peticion.Headers.Add("Access-Control-Request-Method", "GET");
            peticion.Headers.Add("Access-Control-Request-Headers", "authorization");
            return await api.SinToken().SendAsync(peticion);
        }

        var permitido = await PreflightAsync("http://localhost:5105");
        Assert.Equal("http://localhost:5105", permitido.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.False((await PreflightAsync("http://otro-sitio.test")).Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public void Kid_del_token_se_lee_sin_validar()
    {
        Assert.Equal(GeneradorTokensPrueba.Kid, AutenticacionSeguridad.KidDelToken("Bearer " + Servicio()));
        Assert.Null(AutenticacionSeguridad.KidDelToken(null));
        Assert.Null(AutenticacionSeguridad.KidDelToken("Basic abc"));
        Assert.Null(AutenticacionSeguridad.KidDelToken("Bearer no-es-jwt"));
    }

    [Fact]
    public void Modo_de_pruebas_exige_llave_publica()
    {
        var error = Assert.Throws<InvalidOperationException>(() => AutenticacionSeguridad.CrearLlavePruebas(new PruebasLocalesOpciones()));
        Assert.Contains("LlavePublicaPem", error.Message);

        // En variables de entorno el PEM puede venir en una sola línea con \n literales.
        var enUnaLinea = api.Tokens.LlavePublicaPem.Replace("\r", "").Replace("\n", "\\n");
        Assert.Equal(GeneradorTokensPrueba.Kid, AutenticacionSeguridad.CrearLlavePruebas(new PruebasLocalesOpciones { LlavePublicaPem = enUnaLinea }).KeyId);
    }

    private sealed class DocumentoFijo(string contenido) : IDocumentRetriever
    {
        public string? Pedido { get; private set; }

        public Task<string> GetDocumentAsync(string address, CancellationToken cancel)
        {
            Pedido = address;
            return Task.FromResult(contenido);
        }
    }

    [Fact]
    public async Task Plan_B_JWKS_directo_entrega_llaves_que_validan_tokens_de_Seguridad()
    {
        var publica = api.Tokens.Llave.ExportParameters(includePrivateParameters: false);
        var jwks = $$"""
            {"keys":[{"kty":"RSA","kid":"llave-seguridad","use":"sig","alg":"RS256",
              "n":"{{Base64UrlEncoder.Encode(publica.Modulus)}}","e":"{{Base64UrlEncoder.Encode(publica.Exponent)}}"}]}
            """;
        var documento = new DocumentoFijo(jwks);
        var url = AutenticacionSeguridad.UrlJwks("http://localhost:5089/");

        var configuracion = await new RecuperadorJwksDirecto().GetConfigurationAsync(url, documento, CancellationToken.None);

        Assert.Equal("http://localhost:5089/.well-known/jwks.json", documento.Pedido);
        Assert.Equal(AutenticacionSeguridad.Emisor, configuracion.Issuer);
        var token = api.Tokens.Emitir(["SERVICIO"], ["CE"], null, credenciales: api.Tokens.Credenciales("llave-seguridad"));
        var resultado = await new JsonWebTokenHandler().ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = AutenticacionSeguridad.Emisor,
            ValidAudience = AutenticacionSeguridad.Audiencia,
            IssuerSigningKeys = configuracion.SigningKeys,
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256]
        });
        Assert.True(resultado.IsValid, resultado.Exception?.Message);
    }

    /// <summary>Arranca otra instancia de la API con variables distintas y restaura las anteriores.</summary>
    private static WebApplicationFactory<Program> Arrancar(string ambiente, params (string Nombre, string Valor)[] variables)
    {
        var anteriores = variables.Select(v => (v.Nombre, Environment.GetEnvironmentVariable(v.Nombre))).ToList();
        foreach (var (nombre, valor) in variables)
        {
            ApiFixture.Variable(nombre, valor);
        }

        try
        {
            var fabrica = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.UseEnvironment(ambiente));
            _ = fabrica.Server;
            return fabrica;
        }
        finally
        {
            foreach (var (nombre, valor) in anteriores)
            {
                Environment.SetEnvironmentVariable(nombre, valor);
            }
        }
    }

    [Fact]
    public void Modo_de_pruebas_fuera_de_Development_impide_arrancar()
    {
        var error = Assert.ThrowsAny<Exception>(() => Arrancar("Production"));
        Assert.Contains("ModoPruebas", error.ToString());
    }

    [Fact]
    public async Task Exceso_de_peticiones_da_429_en_formato_del_contrato()
    {
        await using var fabrica = Arrancar("Development", ("Seguridad__Proteccion__PeticionesPorMinutoPorIp", "3"));
        var cliente = fabrica.CreateClient();
        cliente.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", Servicio());

        HttpResponseMessage? ultima = null;
        for (var i = 0; i < 5; i++)
        {
            ultima = await cliente.GetAsync(Busqueda);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, ultima!.StatusCode);
        Assert.Equal("DEMASIADAS_PETICIONES", await ApiFixture.CodigoErrorAsync(ultima));
    }
}
