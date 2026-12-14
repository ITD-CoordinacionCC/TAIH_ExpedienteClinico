using System.Security.Cryptography;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

// Tokens del modo de pruebas locales (CLAUDE.md 14.3), solo para Development, mientras Seguridad no entregue
// usuarios de prueba. La llave PRIVADA se crea al vuelo la primera vez y se guarda FUERA del repositorio
// (%LOCALAPPDATA%\TAIH_Expediente); la API solo recibe la pública.
//
//   dotnet run --project tests/TAIH_ExpedienteClinico.TokensPrueba -- llave
//       Imprime la llave pública en una línea para Autenticacion__PruebasLocales__LlavePublicaPem.
//   dotnet run --project tests/TAIH_ExpedienteClinico.TokensPrueba -- EXP_MEDICO [personalUuid]
//   dotnet run --project tests/TAIH_ExpedienteClinico.TokensPrueba -- SERVICIO CE
//       Imprime un token de 60 minutos (usuario de Expediente o servicio de otro módulo).

const string Kid = "pruebas-locales";
var carpeta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TAIH_Expediente");
var archivo = Path.Combine(carpeta, "pruebas-locales-privada.pem");

using var rsa = RSA.Create(2048);
if (File.Exists(archivo))
{
    rsa.ImportFromPem(File.ReadAllText(archivo));
}
else
{
    Directory.CreateDirectory(carpeta);
    File.WriteAllText(archivo, rsa.ExportPkcs8PrivateKeyPem());
    Console.Error.WriteLine($"Llave privada de prueba creada en {archivo} (fuera del repositorio).");
}

if (args.Length == 0 || args[0] == "llave")
{
    Console.WriteLine(rsa.ExportSubjectPublicKeyInfoPem().ReplaceLineEndings("\\n"));
    return 0;
}

// Personal de ejemplo de CLAUDE.md 11 y de las pruebas de integración.
var personalPorRol = new Dictionary<string, string>
{
    ["EXP_REGISTRO"] = "d4e5f6a7-b8c9-4d0e-8f1a-2b3c4d5e6f70",
    ["EXP_MEDICO"] = "b2c3d4e5-f6a7-4b8c-9d0e-1f2a3b4c5d6e",
    ["EXP_ENFERMERIA"] = "a7b8c9d0-e1f2-4a3b-8c4d-5e6f7a8b9c0d",
    ["EXP_RESPONSABLE"] = "f6a7b8c9-d0e1-4f2a-8b3c-4d5e6f7a8b9c",
    ["EXP_ADMIN"] = "b8c9d0e1-f2a3-4b4c-8d5e-6f7a8b9c0d1e"
};

var rol = args[0].ToUpperInvariant();
var claims = new Dictionary<string, object> { ["sub"] = Guid.NewGuid().ToString(), ["jti"] = Guid.NewGuid().ToString(), ["rol"] = rol };
if (rol == "SERVICIO")
{
    if (args.Length < 2)
    {
        Console.Error.WriteLine("Indique el módulo: SERVICIO CE | URG | HOS | QX | IMG | FAR | TS | ALM");
        return 1;
    }

    claims["modulo"] = args[1].ToUpperInvariant();
}
else
{
    claims["modulo"] = "EXP";
    claims["personalUuid"] = args.Length > 1 ? args[1] : personalPorRol.GetValueOrDefault(rol, Guid.NewGuid().ToString());
}

var ahora = DateTime.UtcNow;
Console.WriteLine(new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
{
    Issuer = "hospital-seguridad",
    Audience = "hospital-api",
    Claims = claims,
    IssuedAt = ahora,
    NotBefore = ahora,
    Expires = ahora.AddMinutes(60),
    SigningCredentials = new SigningCredentials(new RsaSecurityKey(rsa) { KeyId = Kid }, SecurityAlgorithms.RsaSha256)
}));
return 0;
