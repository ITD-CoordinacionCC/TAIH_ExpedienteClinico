namespace TAIH_ExpedienteClinico.Application.Comun.Resultados;

/// <summary>Un error en el formato del contrato: <c>{ code, title, detail, status }</c>.</summary>
public sealed record Error(string Codigo, string Titulo, string Detalle, int Estado);

/// <summary>Vista no genérica de un resultado (la usan los behaviors y la API).</summary>
public interface IResultado
{
    bool EsExito { get; }

    IReadOnlyList<Error> Errores { get; }
}

/// <summary>Permite a los behaviors crear un resultado fallido sin conocer <c>T</c>.</summary>
public interface IResultadoFabrica<out TSelf>
{
    static abstract TSelf Fallo(IReadOnlyList<Error> errores);
}

/// <summary>Resultado de un Command o Query: valor y código HTTP de éxito, o lista de errores.</summary>
public sealed class Result<T> : IResultado, IResultadoFabrica<Result<T>>
{
    private Result(T? valor, int estadoExito, IReadOnlyList<Error> errores)
    {
        Valor = valor;
        EstadoExito = estadoExito;
        Errores = errores;
    }

    public T? Valor { get; }

    /// <summary>200 u 201 cuando hay éxito.</summary>
    public int EstadoExito { get; }

    public IReadOnlyList<Error> Errores { get; }

    public bool EsExito => Errores.Count == 0;

    public static Result<T> Exito(T valor) => new(valor, 200, []);

    public static Result<T> Creado(T valor) => new(valor, 201, []);

    public static Result<T> Fallo(Error error) => new(default, 0, [error]);

    public static Result<T> Fallo(IReadOnlyList<Error> errores) =>
        errores.Count == 0
            ? throw new ArgumentException("Un resultado fallido necesita al menos un error.", nameof(errores))
            : new Result<T>(default, 0, errores);

    public static implicit operator Result<T>(Error error) => Fallo(error);
}
