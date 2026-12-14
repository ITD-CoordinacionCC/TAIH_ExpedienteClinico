using FluentValidation;
using MediatR;
using TAIH_ExpedienteClinico.Application.Comun.Resultados;

namespace TAIH_ExpedienteClinico.Application.Comun.Comportamientos;

/// <summary>Ejecuta los validadores de FluentValidation; si alguno falla responde 400 con todos los errores.</summary>
public sealed class ValidacionBehavior<TRequest, TResponse>(IEnumerable<IValidator<TRequest>> validadores)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
    where TResponse : IResultadoFabrica<TResponse>
{
    /// <summary>Código por defecto cuando la regla no define uno propio.</summary>
    public const string CodigoPorDefecto = "DATOS_INVALIDOS";

    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        var contexto = new ValidationContext<TRequest>(request);
        var fallas = new List<FluentValidation.Results.ValidationFailure>();

        foreach (var validador in validadores)
        {
            var resultado = await validador.ValidateAsync(contexto, cancellationToken);
            fallas.AddRange(resultado.Errors);
        }

        if (fallas.Count == 0)
        {
            return await next();
        }

        var errores = fallas
            .Select(f => Errores.DatoInvalido(
                CampoCamelCase(f.PropertyName),
                f.ErrorMessage,
                EsCodigoPropio(f.ErrorCode) ? f.ErrorCode : CodigoPorDefecto))
            .ToList();

        return TResponse.Fallo(errores);
    }

    /// <summary>FluentValidation usa nombres de validador como código (p. ej. NotEmptyValidator); esos no se exponen.</summary>
    private static bool EsCodigoPropio(string? codigo) =>
        !string.IsNullOrEmpty(codigo) && !codigo.EndsWith("Validator", StringComparison.Ordinal);

    private static string CampoCamelCase(string nombre) =>
        string.Join('.', nombre.Split('.').Select(p => p.Length == 0 ? p : char.ToLowerInvariant(p[0]) + p[1..]));
}
