# Abre un túnel de Cloudflare para que los demás equipos prueben la API de Expediente desde su casa.
# Publica en internet SOLO la API (puerto 5104), que exige token; ni la base ni la página. Use solo datos inventados.
#
#   Abrir (o ver la dirección actual y generar tokens nuevos):
#       powershell -ExecutionPolicy Bypass -File scripts/tunel.ps1
#   Cerrar al terminar las pruebas:
#       powershell -ExecutionPolicy Bypass -File scripts/tunel.ps1 -Detener
#
# Antes: scripts/iniciar.ps1. La dirección cambia cada vez que se cierra y se vuelve a abrir.
param([switch]$Detener)

$ErrorActionPreference = "Stop"
$raiz = Split-Path -Parent $PSScriptRoot
$nombre = "expediente-tunel"
$carpeta = Join-Path $env:LOCALAPPDATA "TAIH_Expediente"
$utf8 = New-Object Text.UTF8Encoding($false)

function Existe { return [bool](docker ps -a --filter "name=^$nombre$" --format "{{.Names}}") }

function Leer-Url {
    # cloudflared escribe en stderr: cmd lo une a la salida sin que PowerShell lo tome como error.
    $texto = (cmd /c "docker logs $nombre 2>&1") -join "`n"
    $hallado = [regex]::Matches($texto, "https://[a-z0-9-]+\.trycloudflare\.com")
    if ($hallado.Count) { return $hallado[$hallado.Count - 1].Value } else { return "" }
}

function Responde([string]$direccion) {
    try { return (Invoke-WebRequest $direccion -UseBasicParsing -TimeoutSec 10).StatusCode -eq 200 } catch { return $false }
}

if ($Detener) {
    if (Existe) { docker rm -f $nombre | Out-Null }
    Write-Host "Túnel cerrado: la API ya no se ve desde internet."
    return
}

if (-not (Responde "http://localhost:5104/health")) { throw "La API no está encendida. Corra primero: powershell -ExecutionPolicy Bypass -File scripts/iniciar.ps1" }

if (-not (docker ps --filter "name=^$nombre$" --format "{{.Names}}")) {
    if (Existe) { docker rm -f $nombre | Out-Null }
    Write-Host "Abriendo el túnel..."
    docker run -d --name $nombre --network expediente-clinico_default cloudflare/cloudflared:latest `
        tunnel --no-autoupdate --protocol http2 --url http://mongo:5104 | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "No se pudo abrir el túnel." }
}
$url = ""
for ($i = 0; $i -lt 40 -and -not $url; $i++) { $url = Leer-Url; if (-not $url) { Start-Sleep 2 } }
if (-not $url) { throw "El túnel no dio dirección. Revise: docker logs $nombre" }
$listo = $false
for ($i = 0; $i -lt 30 -and -not $listo; $i++) { $listo = Responde "$url/health"; if (-not $listo) { Start-Sleep 3 } }

# Tokens de prueba, uno por módulo (60 minutos).
$herramienta = Join-Path $raiz "tests\TAIH_ExpedienteClinico.TokensPrueba"
dotnet build $herramienta -v q -nologo | Out-Null
$exe = Join-Path $herramienta "bin\Debug\net10.0\TAIH_ExpedienteClinico.TokensPrueba.exe"
$vence = (Get-Date).AddMinutes(60).ToString("HH:mm")
$texto = "Tokens de prueba de Expediente. Vencen a las $vence. A cada equipo SOLO el suyo.`r`n"
foreach ($m in "CE", "URG", "HOS", "QX", "IMG", "FAR", "TS") { $texto += "`r`n[$m]`r`n$(& $exe SERVICIO $m)`r`n" }
[IO.File]::WriteAllText((Join-Path $carpeta "tokens-modulos.txt"), $texto, $utf8)

# Copia de la guía con la dirección de hoy, para mandarla.
$guia = [IO.File]::ReadAllText((Join-Path $raiz "docs\GUIA-INTEGRACION-EXPEDIENTE.md"))
$guia = $guia.Replace('`http://<IP de Expediente>:5104` (la IP se comparte el día de pruebas)', "``$url``").Replace('http://<IP>:5104', $url)
$descarga = Join-Path $env:USERPROFILE "Downloads\GUIA-INTEGRACION-EXPEDIENTE.md"
[IO.File]::WriteAllText($descarga, $guia, $utf8)

Write-Host ""
if ($listo) { Write-Host "Túnel abierto y respondiendo:" -ForegroundColor Green }
else { Write-Host "Túnel abierto, pero aún no responde desde esta red; espere un minuto y pruebe la dirección:" -ForegroundColor Yellow }
Write-Host "  $url"
Write-Host "Guía para mandar:  $descarga"
Write-Host "Tokens (hasta las $vence): $(Join-Path $carpeta 'tokens-modulos.txt')"
