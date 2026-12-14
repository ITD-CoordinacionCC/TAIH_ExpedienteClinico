using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.IdentityModel.JsonWebTokens;
using Yarp.ReverseProxy.Transforms;

namespace TAIH_ExpedienteClinico.Web;

/// <summary>
/// Inicio de sesión único con Seguridad (contrato v1.3, sección 11): OpenID Connect Authorization Code + PKCE, con este
/// servidor como cliente confidencial. La API sigue validando cada token y aplicando los permisos.
/// </summary>
public static class SesionSeguridad
{
    /// <summary>Encabezado que solo puede poner nuestra página: impide que otro sitio use la cookie (CSRF).</summary>
    public const string EncabezadoPagina = "X-Expediente";

    private const string Cookie = CookieAuthenticationDefaults.AuthenticationScheme;
    private const string Oidc = OpenIdConnectDefaults.AuthenticationScheme;

    public static void AgregarSesionSeguridad(this IServiceCollection servicios, SsoOpciones sso)
    {
        servicios.AddMemoryCache();
        servicios.AddSingleton<ITicketStore, AlmacenSesiones>();
        servicios.AddOptions<CookieAuthenticationOptions>(Cookie)
            .Configure<ITicketStore>((o, almacen) => o.SessionStore = almacen);

        servicios.AddAuthentication(Cookie)
            .AddCookie(Cookie, o =>
            {
                o.Cookie.Name = "expediente_sesion";
                o.Cookie.HttpOnly = true;
                o.Cookie.SameSite = SameSiteMode.Lax;
                o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
                o.SlidingExpiration = false; // dura lo mismo que el token (60 min): Seguridad no da refresh_token
                o.Events.OnRedirectToLogin = c => ErrorAsync(c.HttpContext, 401, "NO_AUTENTICADO", "Inicie sesión para continuar.");
                o.Events.OnRedirectToAccessDenied = c => ErrorAsync(c.HttpContext, 403, "SIN_PERMISO", "No tiene permiso.");
            })
            .AddOpenIdConnect(Oidc, o => ConfigurarOidc(o, sso));
        servicios.AddAuthorization();
        servicios.AddHttpForwarder();
    }

    private static void ConfigurarOidc(OpenIdConnectOptions o, SsoOpciones sso)
    {
        o.Authority = sso.Url;
        o.RequireHttpsMetadata = sso.RequireHttpsMetadata;
        o.ClientId = sso.ClientId;
        o.ClientSecret = sso.ClientSecret;
        o.ResponseType = "code";
        o.ResponseMode = "query";
        o.UsePkce = true;
        o.Scope.Clear();
        o.Scope.Add("openid");
        o.SaveTokens = true; // en AlmacenSesiones, no en el navegador
        o.MapInboundClaims = false;
        // Por defecto estas cookies son SameSite=None, que el navegador rechaza sin HTTPS (red de pruebas).
        o.CorrelationCookie.SameSite = o.NonceCookie.SameSite = SameSiteMode.Lax;
        o.CorrelationCookie.SecurePolicy = o.NonceCookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;

        o.Events.OnRedirectToIdentityProvider = c =>
        {
            c.ProtocolMessage.IssuerAddress = DireccionNavegador(c.ProtocolMessage.IssuerAddress, sso);
            return Task.CompletedTask;
        };
        o.Events.OnRedirectToIdentityProviderForSignOut = c =>
        {
            c.ProtocolMessage.IssuerAddress = DireccionNavegador(c.ProtocolMessage.IssuerAddress, sso);
            c.ProtocolMessage.IdTokenHint = null; // ningún token viaja en la URL
            c.ProtocolMessage.ClientId = sso.ClientId;
            return Task.CompletedTask;
        };
        o.Events.OnTokenValidated = c =>
        {
            var segundos = int.TryParse(c.TokenEndpointResponse?.ExpiresIn, out var s) ? s : 3600;
            c.Properties!.IsPersistent = false;
            c.Properties.IssuedUtc = DateTimeOffset.UtcNow;
            c.Properties.ExpiresUtc = DateTimeOffset.UtcNow.AddSeconds(segundos);
            return Task.CompletedTask;
        };
        o.Events.OnRemoteFailure = c =>
        {
            c.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(SesionSeguridad))
                .LogWarning(c.Failure, "Seguridad no completó el inicio de sesión.");
            var sinRol = c.Request.Query["error"] == "access_denied";
            c.Response.Redirect("/?error=" + (sinRol ? "sin-rol" : "inicio-sesion") + "#/login");
            c.HandleResponse();
            return Task.CompletedTask;
        };
    }

    public static void MapearSesionSeguridad(this WebApplication app, string apiInterna)
    {
        app.MapGet("/sesion", (Delegate)ObtenerAsync);
        app.MapGet("/sesion/entrar", (HttpContext c) => ConSeguridadAsync(c,
            () => c.ChallengeAsync(Oidc, new AuthenticationProperties { RedirectUri = "/" })));
        // POST: la cookie SameSite=Lax no viaja en un POST desde otro sitio, así que nadie puede cerrar la sesión ajena.
        app.MapPost("/sesion/salir", async (HttpContext c) =>
        {
            await c.SignOutAsync(Cookie);
            await ConSeguridadAsync(c, () => c.SignOutAsync(Oidc, new AuthenticationProperties { RedirectUri = "/" }));
        });

        app.MapForwarder("/api/{**ruta}", apiInterna, transformaciones => transformaciones.AddRequestTransform(async contexto =>
            {
                var token = await contexto.HttpContext.GetTokenAsync("access_token");
                contexto.ProxyRequest.Headers.Remove("Cookie");
                contexto.ProxyRequest.Headers.Remove("Authorization");
                contexto.ProxyRequest.Headers.TryAddWithoutValidation("Authorization", $"Bearer {token}");
            }))
            .RequireAuthorization()
            .AddEndpointFilterDeEncabezado();
    }

    /// <summary>Si Seguridad no responde, regresa a la página con un mensaje en lugar de un error 500.</summary>
    private static async Task ConSeguridadAsync(HttpContext contexto, Func<Task> accion)
    {
        try
        {
            await accion();
        }
        catch (Exception error) when (error is InvalidOperationException or HttpRequestException or IOException && !contexto.Response.HasStarted)
        {
            contexto.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(SesionSeguridad))
                .LogWarning(error, "Seguridad no está disponible.");
            contexto.Response.Redirect("/?error=sin-seguridad#/login");
        }
    }

    /// <summary>Datos para pintar el menú. El navegador nunca recibe los tokens.</summary>
    private static async Task<IResult> ObtenerAsync(HttpContext contexto)
    {
        contexto.Response.Headers.CacheControl = "no-store";
        var sesion = await contexto.AuthenticateAsync(Cookie);
        var jwt = sesion.Properties?.GetTokenValue("access_token");
        if (!sesion.Succeeded || jwt is null)
        {
            return Results.Json(new { autenticado = false });
        }

        var token = new JsonWebToken(jwt);
        string[] Valores(string claim) => token.Claims.Where(c => c.Type == claim).Select(c => c.Value).ToArray();
        return Results.Json(new
        {
            autenticado = true,
            rol = Valores("rol"),
            modulo = Valores("modulo"),
            personalUuid = Valores("personalUuid").FirstOrDefault(),
            sub = token.Subject,
            nombre = sesion.Principal.FindFirst("preferred_username")?.Value,
            exp = new DateTimeOffset(token.ValidTo, TimeSpan.Zero).ToUnixTimeSeconds()
        });
    }

    private static void AddEndpointFilterDeEncabezado(this IEndpointConventionBuilder ruta) =>
        ruta.Add(endpoint =>
        {
            var siguiente = endpoint.RequestDelegate!;
            endpoint.RequestDelegate = contexto => contexto.Request.Headers.ContainsKey(EncabezadoPagina)
                ? siguiente(contexto)
                : ErrorAsync(contexto, 403, "ORIGEN_NO_PERMITIDO", "La petición no viene de la página de Expediente.");
        });

    /// <summary>Cambia esquema, host y puerto por los que ve el navegador (dentro de Docker son distintos).</summary>
    public static string DireccionNavegador(string direccion, SsoOpciones sso)
    {
        if (string.IsNullOrWhiteSpace(sso.UrlNavegador))
        {
            return direccion;
        }

        return sso.UrlNavegador.TrimEnd('/') + new Uri(direccion).PathAndQuery;
    }

    private static Task ErrorAsync(HttpContext contexto, int estado, string codigo, string detalle)
    {
        contexto.Response.StatusCode = estado;
        return contexto.Response.WriteAsJsonAsync(new
        {
            errors = new[] { new { code = codigo, title = detalle, detail = detalle, status = estado } }
        });
    }
}
