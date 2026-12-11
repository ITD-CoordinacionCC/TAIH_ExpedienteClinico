using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using TAIH_ExpedienteClinico.Application.Comun.Comportamientos;
using TAIH_ExpedienteClinico.Application.Comun.Seguridad;
using TAIH_ExpedienteClinico.Application.Features.Documentos;
using TAIH_ExpedienteClinico.Application.Features.Gestion;

namespace TAIH_ExpedienteClinico.Application;

public static class DependencyInjection
{
    /// <summary>
    /// Registra MediatR (CQRS) con el pipeline en el orden del contrato:
    /// registro → autorización (403) → validación (400) → handler (404/409/éxito).
    /// </summary>
    public static IServiceCollection AddAplicacion(this IServiceCollection services)
    {
        var ensamblado = typeof(DependencyInjection).Assembly;

        services.AddMediatR(configuracion =>
        {
            configuracion.RegisterServicesFromAssembly(ensamblado);
            configuracion.AddOpenBehavior(typeof(RegistroBehavior<,>));
            configuracion.AddOpenBehavior(typeof(AutorizacionBehavior<,>));
            configuracion.AddOpenBehavior(typeof(ValidacionBehavior<,>));
        });

        services.AddValidatorsFromAssembly(ensamblado, ServiceLifetime.Scoped, includeInternalTypes: false);
        services.AddSingleton<IMapaPermisos, MapaPermisos>();
        services.AddScoped<IEfectosDocumento, EfectosDocumento>();
        services.AddScoped<RegistradorRespaldos>();

        return services;
    }
}
