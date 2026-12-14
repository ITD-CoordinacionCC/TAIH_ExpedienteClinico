using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using NSubstitute;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;
using TAIH_ExpedienteClinico.Infrastructure.Persistencia;
using TAIH_ExpedienteClinico.Infrastructure.Servicios;

namespace TAIH_ExpedienteClinico.UnitTests.Infraestructura;

/// <summary>Arranque tolerante: una elección del replica set no tumba la API, pero un Mongo inalcanzable sí falla al final.</summary>
public sealed class InicializacionMongoTests
{
    [Fact]
    public async Task Mongo_inalcanzable_se_reintenta_y_al_final_falla()
    {
        // Puerto 9 (discard): nada escucha; la selección de servidor se agota rápido con TimeoutException (transitoria).
        var cliente = new MongoClient("mongodb://127.0.0.1:9/?serverSelectionTimeoutMS=100&connectTimeoutMS=100");
        var servicios = new ServiceCollection()
            .AddSingleton(new MongoContexto(cliente, "exp_inalcanzable"))
            .AddSingleton(Options.Create(new MongoOpciones()))
            .AddSingleton(Substitute.For<IReloj>())
            .AddLogging()
            .AddSingleton<InicializadorMongo>()
            .BuildServiceProvider();
        var servicio = new InicializacionMongoHostedService(servicios, NullLogger<InicializacionMongoHostedService>.Instance)
        {
            Espera = TimeSpan.FromMilliseconds(1)
        };

        await Assert.ThrowsAsync<TimeoutException>(() => servicio.StartAsync(CancellationToken.None));
        await servicio.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Error_que_no_es_de_disponibilidad_no_se_reintenta()
    {
        // Sin InicializadorMongo registrado: error de configuración, se propaga de inmediato.
        var servicio = new InicializacionMongoHostedService(new ServiceCollection().BuildServiceProvider(),
            NullLogger<InicializacionMongoHostedService>.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(() => servicio.StartAsync(CancellationToken.None));
    }

    [Fact]
    public void Clasifica_errores_transitorios()
    {
        Assert.True(InicializacionMongoHostedService.EsTransitorio(new TimeoutException()));
        Assert.False(InicializacionMongoHostedService.EsTransitorio(new InvalidOperationException()));
        Assert.False(InicializacionMongoHostedService.EsTransitorio(new ArgumentException()));
    }
}
