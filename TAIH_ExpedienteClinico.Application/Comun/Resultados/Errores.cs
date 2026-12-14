namespace TAIH_ExpedienteClinico.Application.Comun.Resultados;

/// <summary>Catálogo de errores del módulo. Los códigos son parte del contrato: no renombrar.</summary>
public static class Errores
{
    public static Error NoAutenticado() =>
        new("NO_AUTENTICADO", "No autenticado", "Se requiere un token válido emitido por Seguridad.", 401);

    public static Error SinPermiso(string detalle = "No tiene permiso para esta operación.") =>
        new("SIN_PERMISO", "Sin permiso", detalle, 403);

    public static Error ModuloNoCoincide(string? moduloOrigen, string? moduloToken) =>
        new("MODULO_NO_COINCIDE", "Módulo de origen inválido",
            $"moduloOrigen '{moduloOrigen}' no coincide con el módulo del token '{moduloToken}'.", 403);

    public static Error NoEsAutor() =>
        new("NO_ES_AUTOR", "No es el autor", "Solo el autor del documento puede realizar esta operación.", 403);

    public static Error DatoInvalido(string campo, string detalle, string codigo = "DATOS_INVALIDOS") =>
        new(codigo, $"Dato inválido: {campo}", detalle, 400);

    public static Error PacienteNoEncontrado(string pacienteUuid) =>
        new("PACIENTE_NO_ENCONTRADO", "Paciente no encontrado", $"No existe el paciente {pacienteUuid}.", 404);

    public static Error DocumentoNoEncontrado(string folio) =>
        new("DOCUMENTO_NO_ENCONTRADO", "Documento no encontrado", $"No existe el documento {folio}.", 404);

    public static Error ArchivoNoEncontrado(string folio) =>
        new("ARCHIVO_NO_ENCONTRADO", "Archivo no encontrado", $"El documento {folio} no tiene archivo adjunto.", 404);

    public static Error RecursoNoEncontrado(string recurso, string id) =>
        new("RECURSO_NO_ENCONTRADO", $"{recurso} no encontrado", $"No existe {recurso.ToLowerInvariant()} con id {id}.", 404);

    public static Error ExpedienteDuplicado(string curp) =>
        new("EXPEDIENTE_DUPLICADO", "Expediente duplicado",
            $"Ya existe un expediente con la CURP {curp}. Use EXP-1 para obtener su pacienteUuid.", 409);

    /// <summary>15.5: al completar una identidad provisional con una CURP que ya tiene otro expediente.</summary>
    public static Error ExpedienteDuplicado(string curp, string pacienteUuidExistente) =>
        new("EXPEDIENTE_DUPLICADO", "Expediente duplicado",
            $"La CURP {curp} ya pertenece al expediente con pacienteUuid {pacienteUuidExistente}. La fusión de expedientes no está diseñada: se resuelve a mano.", 409);

    public static Error PacienteFallecido(string pacienteUuid) =>
        new("PACIENTE_FALLECIDO", "Paciente fallecido",
            $"El paciente {pacienteUuid} está registrado como fallecido; no se aceptan documentos ni atenciones nuevas.", 409);

    public static Error ExpedienteNoEditable(string estado) =>
        new("EXPEDIENTE_NO_EDITABLE", "Expediente no editable",
            $"El expediente está {estado}: se puede consultar pero no modificar.", 409);

    public static Error EstadoInvalido(string detalle) =>
        new("ESTADO_INVALIDO", "Operación no permitida en el estado actual", detalle, 409);

    public static Error Duplicado(string detalle) =>
        new("REGISTRO_DUPLICADO", "Registro duplicado", detalle, 409);

    public static Error DerechohabienciaNoVigente(string detalle) =>
        new("DERECHOHABIENCIA_NO_VIGENTE", "Derechohabiencia no vigente", detalle, 409);

    public static Error DerechohabienciaNoDisponible() =>
        new("DERECHOHABIENCIA_NO_DISPONIBLE", "Consulta de derechohabiencia no disponible",
            "Trabajo Social no respondió. Reintente o envíe continuarSinValidar=true para abrir pendiente de validar.", 409);
}
