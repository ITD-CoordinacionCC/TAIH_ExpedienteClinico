using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using TAIH_ExpedienteClinico.Application.Comun;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;
using TAIH_ExpedienteClinico.Application.Comun.Seguridad;
using TAIH_ExpedienteClinico.Infrastructure.Integraciones;
using TAIH_ExpedienteClinico.Infrastructure.Persistencia;
using TAIH_ExpedienteClinico.Infrastructure.Persistencia.Repositorios;
using TAIH_ExpedienteClinico.Infrastructure.Servicios;

namespace TAIH_ExpedienteClinico.Infrastructure;

public static class DependencyInjection
{
    /// <summary>MongoDB (primario + réplica), repositorios, integraciones Simulado/Http, PDF, respaldos y opciones.</summary>
    public static IServiceCollection AddInfraestructura(this IServiceCollection services, IConfiguration configuracion)
    {
        services.Configure<MongoOpciones>(configuracion.GetSection(MongoOpciones.Seccion));
        services.Configure<SeguridadOpciones>(configuracion.GetSection(SeguridadOpciones.Seccion));
        services.Configure<IntegracionesOpciones>(configuracion.GetSection(IntegracionesOpciones.Seccion));
        services.Configure<RespaldosOpciones>(configuracion.GetSection(RespaldosOpciones.Seccion));
        services.Configure<ExpedienteOpciones>(configuracion.GetSection(ExpedienteOpciones.Seccion));
        services.Configure<EmergenciaOpciones>(configuracion.GetSection(EmergenciaOpciones.Seccion));
        services.Configure<ArchivosOpciones>(configuracion.GetSection(ArchivosOpciones.Seccion));
        services.Configure<ContenidoOpciones>(configuracion.GetSection(ContenidoOpciones.Seccion));
        services.Configure<AutorizacionOpciones>(configuracion.GetSection(AutorizacionOpciones.Seccion));

        AgregarMongo(services);
        AgregarRepositorios(services);
        AgregarIntegraciones(services, configuracion);

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IReloj, RelojDurango>();
        services.AddSingleton<IGeneradorPdf, GeneradorPdfQuestPdf>();
        services.AddScoped<IServicioRespaldos, ServicioRespaldosMongo>();
        services.AddHostedService<InicializacionMongoHostedService>();
        services.AddHostedService<RespaldoProgramadoService>();
        services.AddHealthChecks().AddCheck<MongoHealthCheck>("mongo");

        return services;
    }

    private static void AgregarMongo(IServiceCollection services)
    {
        ConfiguracionBson.Registrar();

        services.AddSingleton<IMongoClient>(sp =>
        {
            var cadena = sp.GetRequiredService<IOptions<MongoOpciones>>().Value.ConnectionString;
            if (string.IsNullOrWhiteSpace(cadena))
            {
                throw new InvalidOperationException(
                    "Falta Mongo:ConnectionString. Configúrela con User Secrets o la variable de entorno MONGO_CONNECTION_STRING.");
            }

            return new MongoClient(cadena);
        });
        services.AddSingleton(sp => new MongoContexto(
            sp.GetRequiredService<IMongoClient>(),
            sp.GetRequiredService<IOptions<MongoOpciones>>().Value.Database));
        services.AddScoped<SesionMongo>();
        services.AddScoped<IUnidadDeTrabajo, UnidadDeTrabajoMongo>();
        services.AddSingleton<IGeneradorFolios, GeneradorFoliosMongo>();
        services.AddSingleton<IAlmacenArchivos, AlmacenArchivosGridFs>();
        services.AddSingleton<InicializadorMongo>();
    }

    private static void AgregarRepositorios(IServiceCollection services)
    {
        // Escritura (primario, con la sesión de la transacción): una instancia por petición.
        services.AddScoped<IPacientesRepositorio, PacientesRepositorio>();
        services.AddScoped<IDocumentosRepositorio, DocumentosRepositorio>();
        services.AddScoped<IMedicionesRepositorio, MedicionesRepositorio>();
        services.AddScoped<IAlergiasRepositorio, AlergiasRepositorio>();
        services.AddScoped<IDiagnosticosRepositorio, DiagnosticosRepositorio>();
        services.AddScoped<ISolicitudesAddendumRepositorio, SolicitudesAddendumRepositorio>();
        services.AddScoped<IAccesosEmergenciaRepositorio, AccesosEmergenciaRepositorio>();
        services.AddScoped<ISolicitudesInstanciaRepositorio, SolicitudesInstanciaRepositorio>();
        services.AddScoped<IDepuracionesRepositorio, DepuracionesRepositorio>();
        services.AddScoped<IRespaldosRepositorio, RespaldosRepositorio>();

        // Lectura (réplica secundaria): sin estado.
        services.AddSingleton<IPacientesLectura, PacientesLectura>();
        services.AddSingleton<IDocumentosLectura, DocumentosLectura>();
        services.AddSingleton<IMedicionesLectura, MedicionesLectura>();
        services.AddSingleton<IAlergiasLectura, AlergiasLectura>();
        services.AddSingleton<IDiagnosticosLectura, DiagnosticosLectura>();
        services.AddSingleton<ICatalogoCie10Lectura, CatalogoCie10Lectura>();
        services.AddSingleton<ISolicitudesAddendumLectura, SolicitudesAddendumLectura>();
        services.AddSingleton<IAccesosEmergenciaLectura, AccesosEmergenciaLectura>();
        services.AddSingleton<ISolicitudesInstanciaLectura, SolicitudesInstanciaLectura>();
        services.AddSingleton<IRespaldosLectura, RespaldosLectura>();
        services.AddSingleton<IReportesLectura, ReportesLectura>();
    }

    private static void AgregarIntegraciones(IServiceCollection services, IConfiguration configuracion)
    {
        var integraciones = configuracion.GetSection(IntegracionesOpciones.Seccion).Get<IntegracionesOpciones>() ?? new IntegracionesOpciones();
        var timeout = TimeSpan.FromSeconds(integraciones.TimeoutSegundos);

        AgregarTokenServicio(services, configuracion, integraciones.TokenServicio, timeout);

        if (integraciones.Derechohabiencia.EsHttp)
        {
            services.AddHttpClient<IDerechohabienciaClient, DerechohabienciaHttp>(cliente =>
            {
                cliente.BaseAddress = new Uri(integraciones.Derechohabiencia.BaseUrl.TrimEnd('/') + "/");
                cliente.Timeout = timeout;
            });
        }
        else
        {
            services.AddSingleton<IDerechohabienciaClient, DerechohabienciaSimulada>();
        }

        if (integraciones.Personal.EsHttp)
        {
            services.AddHttpClient<IPersonalClient, PersonalHttp>(cliente =>
            {
                cliente.BaseAddress = new Uri(integraciones.Personal.BaseUrl.TrimEnd('/') + "/");
                cliente.Timeout = timeout;
            });
        }
        else
        {
            services.AddSingleton<IPersonalClient, PersonalSimulado>();
        }
    }

    /// <summary>14.3: el token para llamar a otros módulos lo emite Seguridad (client_credentials) o es simulado.</summary>
    private static void AgregarTokenServicio(
        IServiceCollection services, IConfiguration configuracion, IntegracionOpciones opciones, TimeSpan timeout)
    {
        if (!opciones.EsSeguridad)
        {
            services.AddSingleton<ITokenServicioProvider, TokenServicioSimulado>();
            return;
        }

        var seguridad = configuracion.GetSection(SeguridadOpciones.Seccion).Get<SeguridadOpciones>() ?? new SeguridadOpciones();
        if (string.IsNullOrWhiteSpace(seguridad.Url) || string.IsNullOrWhiteSpace(seguridad.ClientSecret))
        {
            throw new InvalidOperationException(
                "Integraciones:TokenServicio:Modo=Seguridad requiere Seguridad:Url y la variable de entorno " +
                $"{SeguridadOpciones.VariableClientSecret} (nunca en el repositorio).");
        }

        services.AddHttpClient(TokenServicioSeguridad.NombreCliente, cliente =>
        {
            cliente.BaseAddress = new Uri(seguridad.Url.TrimEnd('/') + "/");
            cliente.Timeout = timeout;
        });
        services.AddSingleton<ITokenServicioProvider, TokenServicioSeguridad>();
    }
}
