# Levanta Urgencias (versión ligera) en esta máquina, conectado a nuestro Expediente y a la Seguridad local, para
# demostrar que Urgencias nos manda documentos: se atiende a un paciente en Urgencias, se le da de alta y la nota
# inicial y el reporte de atención aparecen en el expediente (http://localhost:5105).
#
# Requisitos: Expediente ya levantado (scripts/iniciar.ps1), que también levanta la Seguridad local.
# Usa el código de Urgencias del submódulo externos/TAIH_Urgencias (se descarga solo la primera vez) sin modificarlo:
#   - 1 nodo de Mongo para Urgencias (sin puertos publicados: no choca con los de Expediente).
#   - 1 sola API de Urgencias en http://localhost:5111 (sin nginx ni réplicas), en modo Development:
#     su pantalla de entrada muestra botones Recepción / Enfermería / Médico para entrar sin SSO.
#   - Expediente en modo HTTP real (los demás módulos de Urgencias quedan simulados).
#   - El token de servicio lo pide a la Seguridad local con la aplicación prueba-urg (modulo=URG).
# El secreto de prueba-urg se copia a %LOCALAPPDATA%\TAIH_Expediente\urgencias-local\urgencias.env, FUERA del repositorio.
#
# Uso:  powershell -ExecutionPolicy Bypass -File scripts/urgencias-local.ps1            (se puede repetir)
#       powershell -ExecutionPolicy Bypass -File scripts/urgencias-local.ps1 -Detener   (los datos se conservan)
param([switch]$Detener)

$ErrorActionPreference = "Stop"
$raiz = Split-Path -Parent $PSScriptRoot
$urgencias = Join-Path $raiz "externos\TAIH_Urgencias"
$carpeta = Join-Path $env:LOCALAPPDATA "TAIH_Expediente\urgencias-local"
$archivoEnv = Join-Path $carpeta "urgencias.env"
$datosSeguridad = Join-Path $env:LOCALAPPDATA "TAIH_Expediente\seguridad-local\datos.json"
$compose = @("compose", "-f", (Join-Path $raiz "dependencias\urgencias\docker-compose.yml"))
$utf8 = New-Object Text.UTF8Encoding($false)

function Responde([string]$direccion) {
    try { return (Invoke-WebRequest $direccion -UseBasicParsing -TimeoutSec 5).StatusCode -eq 200 } catch { return $false }
}

# docker compose exige la variable aunque solo se vaya a detener.
$env:URG_ENV_FILE = $archivoEnv

if ($Detener) {
    if (Test-Path $archivoEnv) { docker @compose stop }
    Write-Host "Urgencias local detenido (los datos se conservan)."
    exit 0
}

Write-Host "1/4 Revisando que Expediente y Seguridad estén arriba..."
if (-not (Responde "http://localhost:5104/health")) { throw "Expediente no responde en http://localhost:5104. Primero ejecute scripts/iniciar.ps1" }
if (-not (Responde "http://localhost:5089/.well-known/jwks.json")) { throw "La Seguridad local no responde en http://localhost:5089. Primero ejecute scripts/iniciar.ps1" }
if (-not (Test-Path $datosSeguridad)) { throw "No se encontraron los datos de la Seguridad local ($datosSeguridad). Ejecute scripts/iniciar.ps1" }

Write-Host "2/4 Código de Urgencias (submódulo externos/TAIH_Urgencias)..."
if (-not (Test-Path (Join-Path $urgencias "Dockerfile"))) {
    git -C $raiz submodule update --init externos/TAIH_Urgencias
    if (-not (Test-Path (Join-Path $urgencias "Dockerfile"))) { throw "No se pudo descargar Urgencias (repositorio TAIH_Urgencias)." }
}

Write-Host "3/4 Variables de Urgencias (fuera del repositorio)..."
$secreto = ([IO.File]::ReadAllText($datosSeguridad) | ConvertFrom-Json).aplicaciones.'prueba-urg'
if (-not $secreto) { throw "La Seguridad local no tiene la aplicación prueba-urg. Ejecute scripts/seguridad-local.ps1" }
New-Item -ItemType Directory -Force $carpeta | Out-Null
$variables = @(
    "# Generado por scripts/urgencias-local.ps1. Solo para pruebas en esta máquina. NO subir a ningún repositorio.",
    "ASPNETCORE_ENVIRONMENT=Development",
    "Jwt__Issuer=hospital-seguridad",
    "Jwt__Audience=hospital-api",
    "Jwt__Authority=http://host.docker.internal:5089",
    "Jwt__RequireHttpsMetadata=false",
    "ModulosExternos__UsarSimulados=true",
    "ModulosExternos__Modulos__ExpedienteClinico__UsarHttp=true",
    "ModulosExternos__Modulos__ExpedienteClinico__BaseUrl=http://expediente-mongo:5104",
    "ModulosExternos__Modulos__ExpedienteClinico__TokenUrl=http://host.docker.internal:5089/connect/token",
    "ModulosExternos__Modulos__ExpedienteClinico__ClientId=prueba-urg",
    "ModulosExternos__Modulos__ExpedienteClinico__ClientSecret=$secreto",
    "ModulosExternos__Modulos__ExpedienteClinico__TimeoutSegundos=5"
)
[IO.File]::WriteAllLines($archivoEnv, [string[]]$variables, $utf8)

Write-Host "4/4 Levantando Urgencias (la primera vez compila la imagen y tarda unos minutos)..."
docker @compose up -d --build
if ($LASTEXITCODE -ne 0) { throw "No se pudo levantar Urgencias. ¿Está levantado Expediente (red expediente-clinico_default)?" }
for ($i = 0; $i -lt 60 -and -not (Responde "http://localhost:5111/Login"); $i++) { Start-Sleep 2 }
if (-not (Responde "http://localhost:5111/Login")) { throw "Urgencias no respondió. Revise: docker logs urgencias-local-api" }

Write-Host ""
Write-Host "Listo. Urgencias está en http://localhost:5111" -ForegroundColor Green
Write-Host "Recorrido (paciente María López, a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d):"
Write-Host "  1. Recepción: Registrar ingreso con el UUID de María."
Write-Host "  2. Enfermería: Triage (signos vitales y prioridad)."
Write-Host "  3. Médico: Valoración -> diagnóstico principal (p. ej. R10.4) -> Notas -> nota inicial -> Egreso (alta)."
Write-Host "  4. En Expediente (http://localhost:5105), documentos de María: llegan la nota (URG) y el reporte de atención."
