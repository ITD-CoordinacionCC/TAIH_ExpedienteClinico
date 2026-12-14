using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using TAIH_ExpedienteClinico.Application.Comun.Resultados;
using TAIH_ExpedienteClinico.Infrastructure.Integraciones;

namespace TAIH_ExpedienteClinico.Api.Comun;

/// <summary>Sección <c>Autenticacion</c>: modo de pruebas locales (CLAUDE.md 14.3), solo para el ambiente Development.</summary>
public sealed class AutenticacionOpciones
{
    public const string Seccion = "Autenticacion";

    /// <summary>Activa el esquema <c>PruebasLocales</c>. La API se niega a arrancar si está activo fuera de Development.</summary>
    public bool ModoPruebas { get; init; }

    public PruebasLocalesOpciones PruebasLocales { get; init; } = new();
}

/// <summary>Llave PÚBLICA de prueba (PEM) y el <c>kid</c> con que se reconocen los tokens de prueba.</summary>
public sealed class PruebasLocalesOpciones
{
    public const string KidPorDefecto = "pruebas-locales";

    /// <summary>Llave pública RSA en PEM. Se acepta en una sola línea con <c>\n</c> literales (variables de entorno).</summary>
    public string LlavePublicaPem { get; init; } = "";

    public string Kid { get; init; } = KidPorDefecto;
}

/// <summary>
/// Validación de JWT según Seguridad v1.2 (CLAUDE.md 14.1): emisor único <c>hospital-seguridad</c>, audiencia
/// <c>hospital-api</c>, solo RS256, llave pública obtenida del JWKS de Seguridad (con caché). Sin HS256, sin llaves
/// compartidas, sin emisores por módulo. Cualquier fallo → 401 en formato del contrato; la falta de rol/módulo
/// (403) la decide <c>AutorizacionBehavior</c>.
/// </summary>
public static class AutenticacionSeguridad
{
    public const string EsquemaSeguridad = "Seguridad";
    public const string EsquemaPruebas = "PruebasLocales";
    public const string EsquemaSelector = "SeguridadOPruebas";

    public const string Emisor = "hospital-seguridad";
    public const string Audiencia = "hospital-api";
    public const string ClaimRol = "rol";
    public const string ClaimModulo = "modulo";
    public const string ClaimPersonalUuid = "personalUuid";
    public const string RutaJwks = ".well-known/jwks.json";

    public static readonly TimeSpan ToleranciaReloj = TimeSpan.FromSeconds(30);

    public static IServiceCollection AddAutenticacionSeguridad(
        this IServiceCollection services, IConfiguration configuracion, IHostEnvironment ambiente)
    {
        var seguridad = configuracion.GetSection(SeguridadOpciones.Seccion).Get<SeguridadOpciones>() ?? new SeguridadOpciones();
        var autenticacion = configuracion.GetSection(AutenticacionOpciones.Seccion).Get<AutenticacionOpciones>()
                            ?? new AutenticacionOpciones();
        ValidarModoPruebas(autenticacion, ambiente);
        if (string.IsNullOrWhiteSpace(seguridad.Url))
        {
            throw new InvalidOperationException("Falta Seguridad:Url (dirección de Seguridad para descargar su JWKS).");
        }

        var autenticar = services.AddAuthentication(autenticacion.ModoPruebas ? EsquemaSelector : EsquemaSeguridad);
        autenticar.AddJwtBearer(EsquemaSeguridad, opciones => ConfigurarSeguridad(opciones, seguridad));

        if (autenticacion.ModoPruebas)
        {
            var llave = CrearLlavePruebas(autenticacion.PruebasLocales);
            autenticar.AddJwtBearer(EsquemaPruebas, opciones =>
            {
                ConfigurarComun(opciones);
                opciones.TokenValidationParameters.IssuerSigningKey = llave;
            });
            autenticar.AddPolicyScheme(EsquemaSelector, "Seguridad o pruebas locales", opciones =>
                opciones.ForwardDefaultSelector = contexto =>
                    KidDelToken(contexto.Request.Headers.Authorization.ToString()) == autenticacion.PruebasLocales.Kid
                        ? EsquemaPruebas
                        : EsquemaSeguridad);
        }

        services.AddAuthorization();
        return services;
    }

    /// <summary>14.3: el modo de pruebas locales solo existe en Development; en cualquier otro ambiente la API no arranca.</summary>
    public static void ValidarModoPruebas(AutenticacionOpciones opciones, IHostEnvironment ambiente)
    {
        if (opciones.ModoPruebas && !ambiente.IsDevelopment())
        {
            throw new InvalidOperationException(
                $"Autenticacion:ModoPruebas=true solo se permite en Development (ambiente actual: {ambiente.EnvironmentName}).");
        }
    }

    /// <summary>Lee el <c>kid</c> del encabezado del JWT sin validarlo (solo para elegir el esquema).</summary>
    public static string? KidDelToken(string? autorizacion)
    {
        const string prefijo = "Bearer ";
        if (string.IsNullOrWhiteSpace(autorizacion) || !autorizacion.StartsWith(prefijo, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var token = autorizacion[prefijo.Length..].Trim();
        var lector = new JsonWebTokenHandler();
        return lector.CanReadToken(token) ? lector.ReadJsonWebToken(token).Kid : null;
    }

    public static RsaSecurityKey CrearLlavePruebas(PruebasLocalesOpciones opciones)
    {
        if (string.IsNullOrWhiteSpace(opciones.LlavePublicaPem))
        {
            throw new InvalidOperationException(
                "Autenticacion:ModoPruebas=true requiere Autenticacion:PruebasLocales:LlavePublicaPem (llave PÚBLICA de prueba).");
        }

        var rsa = RSA.Create();
        rsa.ImportFromPem(opciones.LlavePublicaPem.Replace("\\n", "\n"));
        return new RsaSecurityKey(rsa) { KeyId = opciones.Kid };
    }

    private static void ConfigurarSeguridad(JwtBearerOptions opciones, SeguridadOpciones seguridad)
    {
        ConfigurarComun(opciones);
        opciones.RequireHttpsMetadata = seguridad.RequireHttpsMetadata;
        if (seguridad.JwksDirecto)
        {
            // Plan B (14.1): la metadata de Discovery de Seguridad no es un OIDC completo; se descarga el JWKS directo.
            opciones.ConfigurationManager = new ConfigurationManager<OpenIdConnectConfiguration>(
                UrlJwks(seguridad.Url),
                new RecuperadorJwksDirecto(),
                new HttpDocumentRetriever { RequireHttps = seguridad.RequireHttpsMetadata });
        }
        else
        {
            opciones.Authority = seguridad.Url;
        }
    }

    private static void ConfigurarComun(JwtBearerOptions opciones)
    {
        opciones.Audience = Audiencia;
        opciones.MapInboundClaims = false;
        var parametros = opciones.TokenValidationParameters;
        parametros.ValidIssuer = Emisor;
        parametros.ValidAudience = Audiencia;
        parametros.ValidAlgorithms = [SecurityAlgorithms.RsaSha256];
        parametros.RoleClaimType = ClaimRol;
        parametros.NameClaimType = "sub";
        parametros.ClockSkew = ToleranciaReloj;
        parametros.RequireSignedTokens = true;
        parametros.RequireExpirationTime = true;
        opciones.Events = new JwtBearerEvents
        {
            OnChallenge = async contexto =>
            {
                contexto.HandleResponse();
                await EscritorErrores.EscribirAsync(contexto.HttpContext, Errores.NoAutenticado());
            }
        };
    }

    public static string UrlJwks(string urlSeguridad) => $"{urlSeguridad.TrimEnd('/')}/{RutaJwks}";
}

/// <summary>
/// Convierte el JWKS de Seguridad en una configuración que JwtBearer entiende. <c>ConfigurationManager</c> lo guarda
/// en caché y lo vuelve a pedir si llega un <c>kid</c> desconocido; si Seguridad cae, las llaves ya descargadas siguen
/// validando.
/// </summary>
public sealed class RecuperadorJwksDirecto : IConfigurationRetriever<OpenIdConnectConfiguration>
{
    public async Task<OpenIdConnectConfiguration> GetConfigurationAsync(
        string address, IDocumentRetriever retriever, CancellationToken cancel)
    {
        var documento = await retriever.GetDocumentAsync(address, cancel);
        var jwks = new JsonWebKeySet(documento);
        var configuracion = new OpenIdConnectConfiguration { Issuer = AutenticacionSeguridad.Emisor, JsonWebKeySet = jwks };
        foreach (var llave in jwks.GetSigningKeys())
        {
            configuracion.SigningKeys.Add(llave);
        }

        return configuracion;
    }
}
