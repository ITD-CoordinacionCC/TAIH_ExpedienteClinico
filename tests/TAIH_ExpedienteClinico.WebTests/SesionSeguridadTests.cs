using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using TAIH_ExpedienteClinico.Web;

namespace TAIH_ExpedienteClinico.WebTests;

/// <summary>Inicio de sesión con Seguridad (contrato v1.3): qué ve el navegador y qué se le manda a la API.</summary>
public sealed class SesionSeguridadTests : IAsyncLifetime
{
    private const string Seguridad = "http://seguridad.interna:5089";
    private WebApplication _api = null!;
    private IHeaderDictionary? _recibidos;

    /// <summary>API falsa que anota los encabezados que le llegan.</summary>
    public async Task InitializeAsync()
    {
        // Otra carpeta: en la de salida está el appsettings.json del sitio, que fija el puerto 5105.
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = Path.GetTempPath() });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        _api = builder.Build();
        _api.Map("/api/{**r}", (HttpContext c) =>
        {
            _recibidos = new HeaderDictionary(c.Request.Headers.ToDictionary(h => h.Key, h => h.Value));
            return Results.Json(new { ruta = c.Request.Path.Value + c.Request.QueryString });
        });
        await _api.StartAsync();
    }

    public async Task DisposeAsync() => await _api.DisposeAsync();

    private WebApplicationFactory<Program> Sitio(bool sso = true, string urlNavegador = "", bool seguridadDisponible = true) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Development");
            b.UseSetting("ApiInterna", _api.Urls.First());
            if (sso)
            {
                b.UseSetting("Seguridad:Url", seguridadDisponible ? Seguridad : "http://127.0.0.1:9");
                b.UseSetting("Seguridad:UrlNavegador", urlNavegador);
                b.UseSetting("SEG_CLIENT_SECRET", "secreto-de-prueba");
            }

            b.ConfigureTestServices(s =>
            {
                if (!sso || !seguridadDisponible)
                {
                    return;
                }

                s.PostConfigure<OpenIdConnectOptions>(OpenIdConnectDefaults.AuthenticationScheme, o =>
                    o.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(new OpenIdConnectConfiguration
                    {
                        Issuer = "hospital-seguridad",
                        AuthorizationEndpoint = Seguridad + "/connect/authorize",
                        TokenEndpoint = Seguridad + "/connect/token",
                        EndSessionEndpoint = Seguridad + "/connect/logout"
                    }));
                s.AddSingleton<IStartupFilter, EntradaDePrueba>();
            });
        });

    private static HttpClient Navegador(WebApplicationFactory<Program> sitio) =>
        sitio.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    [Fact]
    public async Task Sin_secreto_configurado_se_queda_el_token_de_pruebas()
    {
        using var sitio = Sitio(sso: false);
        var navegador = Navegador(sitio);
        Assert.Contains("\"sso\":false", await navegador.GetStringAsync("/config.js"));
        Assert.Equal(HttpStatusCode.NotFound, (await navegador.GetAsync("/sesion/entrar")).StatusCode);
    }

    [Fact]
    public async Task Config_indica_sso_y_nunca_expone_el_secreto()
    {
        using var sitio = Sitio();
        var config = await Navegador(sitio).GetStringAsync("/config.js");
        Assert.Contains("\"sso\":true", config);
        Assert.DoesNotContain("secreto-de-prueba", config);
    }

    [Fact]
    public async Task Sin_sesion_la_api_responde_401_en_formato_del_contrato_y_no_se_llama()
    {
        using var sitio = Sitio();
        var navegador = Navegador(sitio);
        Assert.Contains("\"autenticado\":false", await navegador.GetStringAsync("/sesion"));

        var respuesta = await navegador.GetAsync("/api/pacientes");
        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
        Assert.Contains("NO_AUTENTICADO", await respuesta.Content.ReadAsStringAsync());
        Assert.Null(_recibidos);
    }

    [Theory]
    [InlineData("", "http://seguridad.interna:5089/connect/authorize")]
    [InlineData("http://localhost:5089/", "http://localhost:5089/connect/authorize")]
    public async Task Entrar_redirige_a_Seguridad_con_PKCE(string urlNavegador, string destino)
    {
        using var sitio = Sitio(urlNavegador: urlNavegador);
        var respuesta = await Navegador(sitio).GetAsync("/sesion/entrar");

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        var url = respuesta.Headers.Location!.ToString();
        Assert.StartsWith(destino + "?", url);
        Assert.Contains("client_id=expediente", url);
        Assert.Contains("response_type=code", url);
        Assert.Contains("code_challenge_method=S256", url);
        Assert.Contains("nonce=", url);
        Assert.Contains("redirect_uri=http%3A%2F%2Flocalhost%2Fsignin-oidc", url);
        // Sin HTTPS, el navegador rechazaría cookies SameSite=None.
        Assert.All(respuesta.Headers.GetValues("Set-Cookie"), c => Assert.Contains("samesite=lax", c));
    }

    [Fact]
    public async Task Con_sesion_el_token_llega_a_la_api_pero_nunca_al_navegador()
    {
        using var sitio = Sitio();
        var navegador = Navegador(sitio);
        var entrada = await navegador.GetAsync("/prueba-entrar");
        var token = await entrada.Content.ReadAsStringAsync();
        Assert.DoesNotContain(token, string.Join("", entrada.Headers.GetValues("Set-Cookie")));
        Assert.Contains("httponly", string.Join("", entrada.Headers.GetValues("Set-Cookie")));

        var sesion = await navegador.GetStringAsync("/sesion");
        Assert.Contains("EXP_MEDICO", sesion);
        Assert.Contains("EXP_REGISTRO", sesion);
        Assert.DoesNotContain(token, sesion);

        using var peticion = new HttpRequestMessage(HttpMethod.Get, "/api/pacientes?curp=X");
        peticion.Headers.Add(SesionSeguridad.EncabezadoPagina, "1");
        peticion.Headers.Add("Authorization", "Bearer falso");
        var respuesta = await navegador.SendAsync(peticion);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Contains("/api/pacientes?curp=X", await respuesta.Content.ReadAsStringAsync());
        Assert.Equal($"Bearer {token}", _recibidos!.Authorization.ToString());
        Assert.False(_recibidos.ContainsKey("Cookie"));
    }

    [Fact]
    public async Task Otro_sitio_no_puede_usar_la_cookie_para_llamar_a_la_api()
    {
        using var sitio = Sitio();
        var navegador = Navegador(sitio);
        await navegador.GetAsync("/prueba-entrar");

        var respuesta = await navegador.PostAsync("/api/pacientes", new StringContent("x"));
        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
        Assert.Contains("ORIGEN_NO_PERMITIDO", await respuesta.Content.ReadAsStringAsync());
        Assert.Null(_recibidos);
    }

    [Fact]
    public async Task Salir_cierra_la_sesion_aqui_y_en_Seguridad_sin_tokens_en_la_url()
    {
        using var sitio = Sitio();
        var navegador = Navegador(sitio);
        await navegador.GetAsync("/prueba-entrar");

        var respuesta = await navegador.PostAsync("/sesion/salir", null);
        var url = respuesta.Headers.Location!.ToString();
        Assert.StartsWith(Seguridad + "/connect/logout", url);
        Assert.Contains("client_id=expediente", url);
        Assert.DoesNotContain("id_token_hint", url);
        Assert.Contains("\"autenticado\":false", await navegador.GetStringAsync("/sesion"));
    }

    [Theory]
    [InlineData("access_denied", "sin-rol")]
    [InlineData("invalid_request", "inicio-sesion")]
    public async Task Si_Seguridad_rechaza_regresa_a_la_pagina_con_el_motivo(string error, string motivo)
    {
        using var sitio = Sitio();
        var navegador = Navegador(sitio);
        var entrar = await navegador.GetAsync("/sesion/entrar");
        var estado = System.Web.HttpUtility.ParseQueryString(entrar.Headers.Location!.Query)["state"];

        var respuesta = await navegador.GetAsync($"/signin-oidc?error={error}&state={Uri.EscapeDataString(estado!)}");
        Assert.Equal($"/?error={motivo}#/login", respuesta.Headers.Location!.ToString());
    }

    [Fact]
    public async Task Si_Seguridad_esta_caida_regresa_a_la_pagina_con_un_aviso()
    {
        using var sitio = Sitio(seguridadDisponible: false);
        var respuesta = await Navegador(sitio).GetAsync("/sesion/entrar");
        Assert.Equal("/?error=sin-seguridad#/login", respuesta.Headers.Location!.ToString());
    }

    /// <summary>Crea una sesión como la que deja Seguridad al terminar el inicio de sesión.</summary>
    private sealed class EntradaDePrueba : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (HttpContext c, RequestDelegate siguiente) =>
            {
                if (c.Request.Path != "/prueba-entrar")
                {
                    await siguiente(c);
                    return;
                }

                var llave = new SymmetricSecurityKey(new byte[32]);
                var jwt = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
                {
                    Subject = new ClaimsIdentity([new("sub", "u1"), new("rol", "EXP_MEDICO"), new("rol", "EXP_REGISTRO"), new("modulo", "EXP")]),
                    SigningCredentials = new SigningCredentials(llave, SecurityAlgorithms.HmacSha256)
                });
                var propiedades = new AuthenticationProperties { ExpiresUtc = DateTimeOffset.UtcNow.AddHours(1) };
                propiedades.StoreTokens([new AuthenticationToken { Name = "access_token", Value = jwt }]);
                await c.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
                    new ClaimsPrincipal(new ClaimsIdentity([new("sub", "u1")], "prueba")), propiedades);
                await c.Response.WriteAsync(jwt);
            });
            next(app);
        };
    }
}
