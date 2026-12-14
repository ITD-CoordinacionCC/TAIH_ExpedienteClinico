using System.Security.Cryptography;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace TAIH_ExpedienteClinico.IntegrationTests.Infraestructura;

/// <summary>
/// Generador de tokens del modo de pruebas locales (CLAUDE.md 14.3). Crea el par RSA al vuelo en cada ejecución:
/// la API solo recibe la llave PÚBLICA y ninguna llave privada existe en el repositorio.
/// </summary>
public sealed class GeneradorTokensPrueba : IDisposable
{
    public const string Kid = "pruebas-locales";
    public const string Emisor = "hospital-seguridad";
    public const string Audiencia = "hospital-api";

    public RSA Llave { get; } = RSA.Create(2048);

    public string LlavePublicaPem => Llave.ExportSubjectPublicKeyInfoPem();

    public SigningCredentials Credenciales(string kid = Kid) =>
        new(new RsaSecurityKey(Llave) { KeyId = kid }, SecurityAlgorithms.RsaSha256);

    /// <summary>
    /// Token como los de Seguridad. Con un solo rol o módulo el claim va como texto; con varios, como lista (14.2).
    /// </summary>
    public string Emitir(
        IReadOnlyList<string> roles,
        IReadOnlyList<string> modulos,
        string? personalUuid,
        string emisor = Emisor,
        string audiencia = Audiencia,
        TimeSpan? vigencia = null,
        SigningCredentials? credenciales = null)
    {
        var claims = new Dictionary<string, object> { ["sub"] = Guid.NewGuid().ToString(), ["jti"] = Guid.NewGuid().ToString() };
        if (roles.Count > 0)
        {
            claims["rol"] = roles.Count == 1 ? roles[0] : roles.ToArray();
        }

        if (modulos.Count > 0)
        {
            claims["modulo"] = modulos.Count == 1 ? modulos[0] : modulos.ToArray();
        }

        if (personalUuid is not null)
        {
            claims["personalUuid"] = personalUuid;
        }

        var duracion = vigencia ?? TimeSpan.FromMinutes(60);
        var expira = DateTime.UtcNow.Add(duracion);
        var emitido = duracion > TimeSpan.Zero ? DateTime.UtcNow : expira.AddMinutes(-60);
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = emisor,
            Audience = audiencia,
            Claims = claims,
            IssuedAt = emitido,
            NotBefore = emitido,
            Expires = expira,
            SigningCredentials = credenciales ?? Credenciales()
        });
    }

    public void Dispose() => Llave.Dispose();
}
