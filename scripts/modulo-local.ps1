# Levanta en esta máquina, en versión ligera, un módulo real de otro equipo conectado a nuestro Expediente y a la
# Seguridad local, para demostrar que ese módulo nos manda documentos y que aparecen en el expediente
# (http://localhost:5105). El código de cada módulo viene como submódulo en externos/ y no se modifica.
#
#   urgencias  http://localhost:5111  externos/TAIH_Urgencias          dependencias/urgencias/docker-compose.yml
#   piso       http://localhost:4200  externos/TAIH_PisoHospitalario   dependencias/piso/docker-compose.yml
#
# Requisitos: Expediente levantado con scripts/iniciar.ps1 (que también levanta la Seguridad local).
# Cada módulo pide su token de servicio a la Seguridad local con su aplicación de prueba (prueba-urg, prueba-hos).
# Secretos y contraseñas se generan en %LOCALAPPDATA%\TAIH_Expediente\<modulo>-local\modulo.env, FUERA del repositorio.
# Por memoria conviene tener un solo módulo prendido a la vez (Piso usa SQL Server).
#
# Uso:  powershell -ExecutionPolicy Bypass -File scripts/modulo-local.ps1 -Modulo urgencias
#       powershell -ExecutionPolicy Bypass -File scripts/modulo-local.ps1 -Modulo piso
#       powershell -ExecutionPolicy Bypass -File scripts/modulo-local.ps1 -Modulo piso -Detener   (conserva datos)
param(
    [Parameter(Mandatory = $true)][ValidateSet("urgencias", "piso")][string]$Modulo,
    [switch]$Detener
)

$ErrorActionPreference = "Stop"
$raiz = Split-Path -Parent $PSScriptRoot
$utf8 = New-Object Text.UTF8Encoding($false)
$datosSeguridad = Join-Path $env:LOCALAPPDATA "TAIH_Expediente\seguridad-local\datos.json"
$carpeta = Join-Path $env:LOCALAPPDATA "TAIH_Expediente\$Modulo-local"
$archivoEnv = Join-Path $carpeta "modulo.env"

$modulos = @{
    urgencias = @{ Repo = "TAIH_Urgencias"; Aplicacion = "prueba-urg"; Url = "http://localhost:5111/Login"; Contenedor = "urgencias-local-api" }
    piso      = @{ Repo = "TAIH_PisoHospitalario"; Aplicacion = "prueba-hos"; Url = "http://localhost:4200/"; Contenedor = "piso-local-api" }
}
$m = $modulos[$Modulo]
$codigo = Join-Path $raiz "externos\$($m.Repo)"
# Urgencias lee el archivo como env_file del contenedor (URG_ENV_FILE); Piso, como variables de docker compose.
$env:URG_ENV_FILE = $archivoEnv
$compose = @("compose", "-f", (Join-Path $raiz "dependencias\$Modulo\docker-compose.yml"))
if ($Modulo -eq "piso") { $compose += @("--env-file", $archivoEnv) }

function Responde([string]$direccion, [int]$intentos = 1) {
    for ($i = 0; $i -lt $intentos; $i++) {
        try { if ((Invoke-WebRequest $direccion -UseBasicParsing -TimeoutSec 10).StatusCode -eq 200) { return $true } } catch { Start-Sleep 2 }
    }
    return $false
}

function Nueva-Contrasena {
    $bytes = New-Object byte[] 18
    $azar = [Security.Cryptography.RandomNumberGenerator]::Create()
    $azar.GetBytes($bytes); $azar.Dispose()
    # Letras y dígitos al azar más un prefijo fijo que cumple la política de SQL Server (mayúscula, minúscula, dígito, símbolo).
    return "Lc9#" + ([Convert]::ToBase64String($bytes) -replace "[^A-Za-z0-9]", "x")
}

function Leer-Valor([string]$clave) {
    if (-not (Test-Path $archivoEnv)) { return "" }
    $linea = [IO.File]::ReadAllLines($archivoEnv) | Where-Object { $_ -like "$clave=*" } | Select-Object -Last 1
    if ($linea) { return $linea.Substring($clave.Length + 1) } else { return "" }
}

if ($Detener) {
    if (Test-Path $archivoEnv) { docker @compose stop }
    Write-Host "$Modulo local detenido (los datos se conservan)."
    exit 0
}

Write-Host "1/4 Revisando que Expediente y Seguridad estén arriba..."
if (-not (Responde "http://localhost:5104/health" 3)) { throw "Expediente no responde en http://localhost:5104. Primero ejecute scripts/iniciar.ps1" }
if (-not (Responde "http://localhost:5089/.well-known/jwks.json" 3)) { throw "La Seguridad local no responde en http://localhost:5089. Primero ejecute scripts/iniciar.ps1" }
if (-not (Test-Path $datosSeguridad)) { throw "No se encontraron los datos de la Seguridad local ($datosSeguridad). Ejecute scripts/iniciar.ps1" }

Write-Host "2/4 Código del módulo (submódulo externos/$($m.Repo))..."
if (-not (Test-Path (Join-Path $codigo "Dockerfile"))) {
    git -C $raiz submodule update --init "externos/$($m.Repo)"
    if (-not (Test-Path (Join-Path $codigo "Dockerfile"))) { throw "No se pudo descargar el repositorio $($m.Repo)." }
}

Write-Host "3/4 Variables del módulo (fuera del repositorio)..."
$secreto = ([IO.File]::ReadAllText($datosSeguridad) | ConvertFrom-Json).aplicaciones.($m.Aplicacion)
if (-not $secreto) { throw "La Seguridad local no tiene la aplicación $($m.Aplicacion). Ejecute scripts/seguridad-local.ps1" }
New-Item -ItemType Directory -Force $carpeta | Out-Null
$encabezado = "# Generado por scripts/modulo-local.ps1. Solo para pruebas en esta máquina. NO subir a ningún repositorio."
if ($Modulo -eq "urgencias") {
    $variables = @(
        $encabezado,
        "ASPNETCORE_ENVIRONMENT=Development",
        "Jwt__Issuer=hospital-seguridad",
        "Jwt__Audience=hospital-api",
        "Jwt__Authority=http://host.docker.internal:5089",
        "Jwt__RequireHttpsMetadata=false",
        "ModulosExternos__UsarSimulados=true",
        "ModulosExternos__Modulos__ExpedienteClinico__UsarHttp=true",
        "ModulosExternos__Modulos__ExpedienteClinico__BaseUrl=http://expediente-mongo:5104",
        "ModulosExternos__Modulos__ExpedienteClinico__TokenUrl=http://host.docker.internal:5089/connect/token",
        "ModulosExternos__Modulos__ExpedienteClinico__ClientId=$($m.Aplicacion)",
        "ModulosExternos__Modulos__ExpedienteClinico__ClientSecret=$secreto",
        "ModulosExternos__Modulos__ExpedienteClinico__TimeoutSegundos=5"
    )
} else {
    # La contraseña de SQL Server se conserva: la base ya creada solo acepta la primera.
    $contrasena = Leer-Valor "PISO_SQL_PASSWORD"
    if (-not $contrasena) { $contrasena = Nueva-Contrasena }
    $variables = @($encabezado, "PISO_SQL_PASSWORD=$contrasena", "PISO_CLIENT_SECRET=$secreto")
}
[IO.File]::WriteAllLines($archivoEnv, [string[]]$variables, $utf8)

Write-Host "4/4 Levantando $Modulo (la primera vez compila las imágenes y tarda varios minutos)..."
docker @compose up -d --build
if ($LASTEXITCODE -ne 0) { throw "No se pudo levantar $Modulo. ¿Está levantado Expediente (red expediente-clinico_default)?" }
for ($i = 0; $i -lt 90 -and -not (Responde $m.Url); $i++) { Start-Sleep 2 }
if (-not (Responde $m.Url)) { throw "$Modulo no respondió. Revise: docker logs $($m.Contenedor)" }

Write-Host ""
Write-Host "Listo. $Modulo está en $($m.Url -replace '/Login$', '/')" -ForegroundColor Green
Write-Host "El recorrido para mostrar que nos llegan sus documentos está en docs/PRESENTACION.md, sección 6.0."
