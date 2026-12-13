# Levanta TODO Expediente Clínico con un solo comando y deja el .env listo.
#
#   Trabajar sola en esta máquina (con la Seguridad local):
#       powershell -ExecutionPolicy Bypass -File scripts/iniciar.ps1
#   Pruebas con otros equipos en la misma red, con la Seguridad común (pide el secreto la primera vez):
#       powershell -ExecutionPolicy Bypass -File scripts/iniciar.ps1 -Red -IpSeguridad 192.168.1.50
#   Pruebas con otros equipos en la misma red, SIN Seguridad común (genera un token de 60 min por módulo):
#       powershell -ExecutionPolicy Bypass -File scripts/iniciar.ps1 -Red
#   Apagar todo (los datos se conservan):
#       powershell -ExecutionPolicy Bypass -File scripts/iniciar.ps1 -Detener
param([switch]$Red, [string]$IpSeguridad, [switch]$Detener, [switch]$SinFirewall)

$ErrorActionPreference = "Stop"
$raiz = Split-Path -Parent $PSScriptRoot
$archivoEnv = Join-Path $raiz ".env"
$carpeta = Join-Path $env:LOCALAPPDATA "TAIH_Expediente"
$compose = @("compose", "--project-directory", $raiz, "-f", (Join-Path $raiz "docker-compose.yml"), "-f", (Join-Path $raiz "docker-compose.completo.yml"))
$seguridadLocal = Join-Path $PSScriptRoot "seguridad-local.ps1"
$utf8 = New-Object Text.UTF8Encoding($false)

function Leer-Env([string]$clave) {
    $linea = [IO.File]::ReadAllLines($archivoEnv) | Where-Object { $_ -like "$clave=*" } | Select-Object -Last 1
    if ($linea) { return $linea.Substring($clave.Length + 1) } else { return "" }
}

function Poner-Env([string]$clave, [string]$valor) {
    $lineas = @([IO.File]::ReadAllLines($archivoEnv) | Where-Object { $_ -notlike "$clave=*" })
    [IO.File]::WriteAllLines($archivoEnv, [string[]]($lineas + "$clave=$valor"), $utf8)
}

function Responde([string]$direccion) {
    try { return (Invoke-WebRequest $direccion -UseBasicParsing -TimeoutSec 5).StatusCode -eq 200 } catch { return $false }
}

function Docker-Activo {
    $previa = $ErrorActionPreference; $ErrorActionPreference = "SilentlyContinue"
    docker info 2>$null | Out-Null
    $activo = ($LASTEXITCODE -eq 0); $ErrorActionPreference = $previa
    return $activo
}

if ($Detener) {
    & $seguridadLocal -Detener
    docker @compose stop
    Write-Host "Todo apagado. Los datos se conservan."
    return
}

Write-Host "[1/4] Docker..." -ForegroundColor Cyan
if (-not (Docker-Activo)) {
    $escritorio = Join-Path $env:ProgramFiles "Docker\Docker\Docker Desktop.exe"
    if (-not (Test-Path $escritorio)) { throw "Docker Desktop no está instalado." }
    Write-Host "      Abriendo Docker Desktop, puede tardar unos minutos..."
    Start-Process $escritorio
    for ($i = 0; $i -lt 80 -and -not (Docker-Activo); $i++) { Start-Sleep 3 }
    if (-not (Docker-Activo)) { throw "Docker Desktop no arrancó. Ábralo a mano, espere a 'Engine running' y repita." }
}

if (-not (Test-Path $archivoEnv)) { Copy-Item (Join-Path $raiz ".env.example") $archivoEnv }

$herramienta = Join-Path $raiz "tests\TAIH_ExpedienteClinico.TokensPrueba"
$exe = Join-Path $herramienta "bin\Debug\net10.0\TAIH_ExpedienteClinico.TokensPrueba.exe"
function Preparar-Herramienta {
    dotnet build $herramienta -v q -nologo | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "No compiló el generador de tokens de prueba." }
}

Write-Host "[2/4] Seguridad y .env..." -ForegroundColor Cyan
if ($IpSeguridad) {
    # Seguridad común: antes de tocar el .env se comprueba que responda y que el secreto sea correcto.
    $Red = $true
    $urlSeguridad = if ($IpSeguridad -like "http*") { $IpSeguridad.TrimEnd("/") } else { "http://${IpSeguridad}:5089" }
    if (-not (Responde "$urlSeguridad/.well-known/jwks.json")) {
        throw "Seguridad no responde en $urlSeguridad. Revise la IP, que estén en la misma red y que la tengan encendida."
    }
    $archivoSecreto = Join-Path $carpeta "secreto-red.txt"
    $secreto = if (Test-Path $archivoSecreto) { [IO.File]::ReadAllText($archivoSecreto) } else { "" }
    $correcto = $false
    while (-not $correcto) {
        if ($secreto) {
            try {
                $cuerpo = @{ grant_type = "client_credentials"; client_id = "expediente"; client_secret = $secreto }
                Invoke-RestMethod "$urlSeguridad/connect/token" -Method Post -Body $cuerpo | Out-Null
                $correcto = $true
            } catch { Write-Host "      Seguridad rechazó el secreto de 'expediente'. Verifíquelo con ellos." -ForegroundColor Yellow }
        }
        if (-not $correcto) {
            $seguro = Read-Host "      Pegue el client_secret que entregó Seguridad (no se ve al escribir; Ctrl+C para salir)" -AsSecureString
            $secreto = (New-Object Net.NetworkCredential("", $seguro)).Password.Trim()
        }
    }
    New-Item -ItemType Directory -Force $carpeta | Out-Null
    [IO.File]::WriteAllText($archivoSecreto, $secreto, $utf8)
    Poner-Env "SEGURIDAD_URL" $urlSeguridad
    Poner-Env "SEG_CLIENT_SECRET" $secreto
    Poner-Env "EXP_MODO_PRUEBAS" "false"
} else {
    & $seguridadLocal 6>$null
    Poner-Env "SEGURIDAD_URL" ""
    Poner-Env "EXP_MODO_PRUEBAS" "true"
    Preparar-Herramienta
    Poner-Env "EXP_PRUEBAS_LLAVE_PUBLICA" ([string](& $exe llave))
}

Write-Host "[3/4] Base de datos, API y página..." -ForegroundColor Cyan
docker @compose up -d
if ($LASTEXITCODE -ne 0) { throw "docker compose falló; revise el mensaje de arriba." }
for ($i = 0; $i -lt 60 -and -not ((Responde "http://localhost:5104/health") -and (Responde "http://localhost:5105/health")); $i++) { Start-Sleep 3 }
if (-not (Responde "http://localhost:5104/health")) { throw "La API no respondió. Revise: docker logs expediente-clinico-api-1" }
if (-not (Responde "http://localhost:5105/health")) { throw "La página no respondió. Revise: docker logs expediente-clinico-web-1" }

Write-Host "[4/4] Listo." -ForegroundColor Cyan
Write-Host ""
Write-Host "Página:  http://localhost:5105" -ForegroundColor Green
if (-not $IpSeguridad) {
    $datos = [IO.File]::ReadAllText((Join-Path $carpeta "seguridad-local\datos.json")) | ConvertFrom-Json
    Write-Host "Usuario: exp.medico   (o exp.registro, exp.enfermeria, exp.responsable, exp.admin)"
    Write-Host "Clave:   $($datos.usuarios)"
}
if (-not $Red) { return }

# ---- Pruebas con otros equipos ----
$ip = Get-NetIPConfiguration | Where-Object { $_.IPv4DefaultGateway -and $_.NetAdapter.Status -eq "Up" } |
    Select-Object -First 1 | ForEach-Object { $_.IPv4Address[0].IPAddress }
if (-not $ip) { throw "No hay red activa. Conéctese al Wi-Fi o hotspot y repita." }

if (-not $SinFirewall -and -not (Get-NetFirewallRule -DisplayName "Expediente API" -ErrorAction SilentlyContinue)) {
    Write-Host ""
    Write-Host "Windows va a pedir permiso para abrir el puerto 5104 a los equipos de su misma red: acepte." -ForegroundColor Yellow
    $regla = "New-NetFirewallRule -DisplayName 'Expediente API' -Direction Inbound -Protocol TCP -LocalPort 5104 -RemoteAddress LocalSubnet -Action Allow"
    try { Start-Process powershell -Verb RunAs -Wait -ArgumentList "-NoProfile -Command `"$regla`"" }
    catch { Write-Host "No se abrió el puerto: los demás no podrán conectarse." -ForegroundColor Red }
}

Write-Host ""
Write-Host "Mande esto a los demás equipos:" -ForegroundColor Green
Write-Host "  API de Expediente Clínico: http://${ip}:5104"
Write-Host "  Para comprobar que nos ven, abran en el navegador: http://${ip}:5104/health"
if ($IpSeguridad) {
    Write-Host "  Usen su token de servicio de la Seguridad común ($urlSeguridad)."
} else {
    $archivoTokens = Join-Path $carpeta "tokens-modulos.txt"
    $texto = "Tokens de prueba de Expediente, generados $(Get-Date -Format 'yyyy-MM-dd HH:mm'). Duran 60 minutos. Solo para probar.`r`n"
    foreach ($m in "CE", "URG", "HOS", "QX", "IMG", "FAR", "TS") { $texto += "`r`n[$m]`r`n$(& $exe SERVICIO $m 2>$null)`r`n" }
    [IO.File]::WriteAllText($archivoTokens, $texto, $utf8)
    Write-Host "  Cada equipo usa su token de prueba (60 min)."
    Write-Host ""
    Write-Host "Los tokens están en $archivoTokens : dé a cada equipo SOLO el suyo." -ForegroundColor Yellow
    Write-Host "Al vencer, repita este comando para generar otros."
}
