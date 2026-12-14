# Levanta en esta máquina, en Docker, un módulo real de otro equipo (su propio código, submódulo en externos/, sin
# modificarlo) conectado a nuestro Expediente y a la Seguridad local. Sirve para demostrar las dependencias: que el
# módulo nos manda documentos o nos consulta, y que se ve en el expediente (http://localhost:5105).
#
#   Módulo      Página                  Código                           Docker compose
#   urgencias   http://localhost:5111   externos/TAIH_Urgencias          dependencias/urgencias/docker-compose.yml
#   piso        http://localhost:4200   externos/TAIH_PisoHospitalario   dependencias/piso/docker-compose.yml
#   farmacia    http://localhost:5209   externos/TAIH_Farmacias          dependencias/farmacia/docker-compose.yml
#   quirofano   http://localhost:5207   externos/TAIH_Quirofano          dependencias/quirofano/docker-compose.yml
#   imagenologia http://localhost:5027  externos/TAIH_Imagenologia       dependencias/imagenologia/docker-compose.yml
#   consulta-externa http://localhost:5203 externos/TAIH_ConsultaExterna dependencias/consulta-externa/docker-compose.yml
#   trabajo-social http://localhost:4300 externos/TAIH_TrabajoSocial  dependencias/trabajo-social/docker-compose.yml
#     (con Trabajo Social arriba, la API de Expediente consulta TS-A y TS-B reales; al detenerlo vuelve a Simulado)
#
# Requisitos: Expediente levantado con scripts/iniciar.ps1 (que también levanta la Seguridad local).
# Cada módulo pide su token de servicio a la Seguridad local con su aplicación de prueba (prueba-urg, prueba-hos...).
# Secretos y contraseñas se generan en %LOCALAPPDATA%\TAIH_Expediente\<modulo>-local\modulo.env, FUERA del repositorio.
# Por memoria solo corre un módulo a la vez: al levantar uno, el script apaga los demás.
#
# Uso:  powershell -ExecutionPolicy Bypass -File scripts/modulo-local.ps1 -Modulo urgencias
#       powershell -ExecutionPolicy Bypass -File scripts/modulo-local.ps1 -Modulo urgencias -Detener   (conserva datos)
#       powershell -ExecutionPolicy Bypass -File scripts/modulo-local.ps1 -DetenerTodos
param(
    [ValidateSet("urgencias", "piso", "farmacia", "quirofano", "imagenologia", "consulta-externa", "trabajo-social")][string]$Modulo,
    [switch]$Detener,
    [switch]$DetenerTodos
)

$ErrorActionPreference = "Stop"
$raiz = Split-Path -Parent $PSScriptRoot
$utf8 = New-Object Text.UTF8Encoding($false)
$datosSeguridad = Join-Path $env:LOCALAPPDATA "TAIH_Expediente\seguridad-local\datos.json"

# Repo: submódulo. Aplicacion: su cliente en la Seguridad local. Url: página que debe responder al terminar.
# Secreto: variable de compose que recibe el secreto de la aplicación. Contrasenas: variables generadas una sola vez
# (una base ya creada solo acepta su primera contraseña). Urgencias recibe el archivo como env_file del contenedor.
$modulos = [ordered]@{
    urgencias = @{ Repo = "TAIH_Urgencias"; Aplicacion = "prueba-urg"; Url = "http://localhost:5111/Login"; Contenedor = "urgencias-local-api" }
    piso      = @{ Repo = "TAIH_PisoHospitalario"; Aplicacion = "prueba-hos"; Url = "http://localhost:4200/"; Contenedor = "piso-local-api"
                   Secreto = "PISO_CLIENT_SECRET"; Contrasenas = @("PISO_SQL_PASSWORD") }
    farmacia  = @{ Repo = "TAIH_Farmacias"; Aplicacion = "prueba-far"; Url = "http://localhost:5209/"; Contenedor = "farmacia-local-api"
                   Secreto = "FAR_CLIENT_SECRET"; Contrasenas = @("FAR_PG_PASSWORD") }
    quirofano = @{ Repo = "TAIH_Quirofano"; Aplicacion = "qx-web"; Url = "http://localhost:5107/salud"; Pagina = "http://localhost:5207/"; Contenedor = "quirofano-local-api"
                   Secreto = "QX_CLIENT_SECRET"; Contrasenas = @("QX_DB_PASSWORD", "QX_REPLICACION_PASSWORD", "QX_DB_API_PASSWORD")
                   # Sus Dockerfiles copian la salida de dotnet publish (ver su docker-compose.yml).
                   Publicar = @("Quirofano.Api", "Quirofano.Web") }
    imagenologia = @{ Repo = "TAIH_Imagenologia"; Aplicacion = "prueba-img"; Url = "http://localhost:5027/"; Contenedor = "imagenologia-local-api"
                   Secreto = "IMG_CLIENT_SECRET"; Contrasenas = @("IMG_PG_PASSWORD")
                   # Exige HTTPS hacia Expediente: certificado propio de esta laptop (ver dependencias/imagenologia).
                   Certificado = "expediente-tls" }
    # Aún firma sus tokens con HS256 propio: sus envíos a Expediente van a su simulador (ver su docker-compose.yml).
    "consulta-externa" = @{ Repo = "TAIH_ConsultaExterna"; Url = "http://localhost:5203/"; Contenedor = "consulta-externa-local-api"
                   Contrasenas = @("CE_DB_PASSWORD", "CE_DB_APP_PASSWORD", "CE_REPLICACION_PASSWORD")
                   Llaves = @("CE_JWT_LLAVE"); ContrasenaUsuarios = "CE_USUARIOS_PASSWORD"
                   Publicar = @("ConsultaExterna.Api", "ConsultaExterna.Web") }
    # Expediente consulta en él la derechohabiencia (TS-A) y el personal (TS-B): la API de Expediente pasa a modo Http.
    "trabajo-social" = @{ Repo = "TAIH_TrabajoSocial"; Aplicacion = "prueba-ts"; Contenedor = "trabajo-social-local-api"
                   Url = "http://localhost:5080/api/derechohabiencias?curp=VIGE900101HDGRRS01"; Pagina = "http://localhost:4300/"
                   Secreto = "TS_CLIENT_SECRET"; Contrasenas = @("TS_SA_PASSWORD") }
}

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

# Autoridad certificadora propia de esta laptop y un certificado para $nombre, con el openssl de Git para Windows.
# Las llaves privadas quedan en $carpeta (fuera del repositorio).
function Nuevo-Certificado([string]$carpeta, [string]$nombre) {
    $openssl = Join-Path $env:ProgramFiles "Git\usr\bin\openssl.exe"
    if (-not (Test-Path $openssl)) { throw "No se encontró openssl (viene con Git para Windows): $openssl" }
    New-Item -ItemType Directory -Force $carpeta | Out-Null
    $ca = Join-Path $carpeta "ca"; $srv = Join-Path $carpeta $nombre
    # Start-Process: openssl escribe avisos en stderr, que en PowerShell 5.1 se volverían errores.
    $pasos = @(
        "req -x509 -newkey rsa:2048 -nodes -days 825 -subj `"/CN=TAIH Expediente laptop CA`" -keyout `"$ca.key`" -out `"$ca.crt`"",
        "req -x509 -newkey rsa:2048 -nodes -days 825 -subj `"/CN=$nombre`" -addext `"subjectAltName=DNS:$nombre`" -addext `"extendedKeyUsage=serverAuth`" -CA `"$ca.crt`" -CAkey `"$ca.key`" -keyout `"$srv.key`" -out `"$srv.crt`""
    )
    foreach ($argumentos in $pasos) { Start-Process $openssl -ArgumentList $argumentos -Wait -WindowStyle Hidden | Out-Null }
    if (-not (Test-Path "$srv.crt")) { throw "No se pudo generar el certificado $nombre." }
}

function Leer-Valor([string]$archivo, [string]$clave) {
    if (-not (Test-Path $archivo)) { return "" }
    $linea = [IO.File]::ReadAllLines($archivo) | Where-Object { $_ -like "$clave=*" } | Select-Object -Last 1
    if ($linea) { return $linea.Substring($clave.Length + 1) } else { return "" }
}

function Archivo-Env([string]$nombre) { return (Join-Path $env:LOCALAPPDATA "TAIH_Expediente\$nombre-local\modulo.env") }

function Compose([string]$nombre) {
    $archivo = Archivo-Env $nombre
    $env:URG_ENV_FILE = $archivo
    $argumentos = @("compose", "-f", (Join-Path $raiz "dependencias\$nombre\docker-compose.yml"))
    if ($nombre -ne "urgencias") { $argumentos += @("--env-file", $archivo) }
    return , $argumentos
}

# TS-A y TS-B de la API de Expediente: Http contra el Trabajo Social local o Simulado (docker-compose.completo.yml).
function Cambiar-ModoTrabajoSocial([string]$modo) {
    Write-Host "    API de Expediente: derechohabiencia y personal en modo $modo..."
    $env:EXP_TS_MODO = $modo
    $anterior = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    docker compose --project-directory $raiz -f (Join-Path $raiz "docker-compose.yml") -f (Join-Path $raiz "docker-compose.completo.yml") up -d api 2>&1 | Out-Null
    $ErrorActionPreference = $anterior
    Remove-Item Env:EXP_TS_MODO
    if (-not (Responde "http://localhost:5104/health" 30)) { Write-Warning "La API de Expediente tardó en volver; revise: docker logs expediente-clinico-api-1" }
}

# Su base: un solo SQL Server con sus scripts (como su docker-compose, sin la réplica) y María con derechohabiencia
# vigente, para que el mismo pacienteUuid sirva en los dos módulos. Todo idempotente.
function Preparar-TrabajoSocial([string]$contrasena) {
    $sql = @("exec", "trabajo-social-local-db", "/opt/mssql-tools18/bin/sqlcmd", "-S", "localhost", "-U", "sa", "-P", $contrasena, "-C", "-I", "-b")
    $anterior = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    $lista = docker @sql -h -1 -W -Q "SET NOCOUNT ON; SELECT CASE WHEN OBJECT_ID('TAIH_TrabajoSocial.dbo.ts_aviso_externo') IS NULL THEN 0 ELSE 1 END" 2>$null
    if ("$lista".Trim() -ne "1") {
        Write-Host "    Creando la base de Trabajo Social con sus scripts (solo la primera vez)..."
        $scripts = @("init.sql")
        $primaria = Join-Path $raiz "externos\TAIH_TrabajoSocial\db\replica-setup\primary"
        $scripts += Get-ChildItem $primaria -Filter "*-PRIMARY-*.sql" | Sort-Object { [int]($_.Name -replace '^(\d+).*', '$1') }, Name | ForEach-Object { "replica-setup/primary/$($_.Name)" }
        $replica = Join-Path $raiz "externos\TAIH_TrabajoSocial\db\replica-setup\replica"
        $scripts += Get-ChildItem $replica -Filter "*-REPLICA-*.sql" | Sort-Object Name | ForEach-Object { "replica-setup/replica/$($_.Name)" }
        $scripts += "recursos-humanos/01-rh-lecturas.sql"
        foreach ($s in $scripts) {
            if ($s -eq "init.sql") { docker @sql -i "/scripts/$s" 2>&1 | Out-Null }
            else { docker @sql -d TAIH_TrabajoSocial -i "/scripts/$s" 2>&1 | Out-Null }
            if ($LASTEXITCODE -ne 0) { $ErrorActionPreference = $anterior; throw "Falló su script $s" }
            if ($s -eq "init.sql") {
                # Columnas de RR. HH. que piden sus scripts de personal de prueba (igual que la demo de Urgencias).
                docker @sql -d TAIH_TrabajoSocial -Q "IF COL_LENGTH('dbo.rh_empleado','especialidad') IS NULL ALTER TABLE dbo.rh_empleado ADD especialidad VARCHAR(100) NULL; IF COL_LENGTH('dbo.rh_empleado','cedula_profesional') IS NULL ALTER TABLE dbo.rh_empleado ADD cedula_profesional VARCHAR(30) NULL;" 2>&1 | Out-Null
            }
        }
    }
    $maria = "a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d"
    docker @sql -d TAIH_TrabajoSocial -Q @"
IF NOT EXISTS (SELECT 1 FROM dbo.paciente_paciente WHERE uuid_expediente = '$maria' OR curp = 'LOHM900101MDGPRR01')
    INSERT INTO dbo.paciente_paciente (id_paciente, uuid_expediente, nombre, curp, fecha_nacimiento, sexo)
    VALUES (2990, '$maria', N'María López Hernández', 'LOHM900101MDGPRR01', '1990-01-01', 'F');
IF NOT EXISTS (SELECT 1 FROM dbo.paciente_derechohabiencia d JOIN dbo.paciente_paciente p ON p.id_paciente = d.id_paciente
               WHERE p.curp = 'LOHM900101MDGPRR01')
    INSERT INTO dbo.paciente_derechohabiencia (id_paciente, institucion, numero_afiliacion, estado, tipo, vigente_hasta, clinica_adscripcion)
    SELECT id_paciente, 'ISSSTE', '29902990299', 'Vigente', 'TITULAR', '2027-12-31', 'UMF 01'
    FROM dbo.paciente_paciente WHERE curp = 'LOHM900101MDGPRR01';
"@ 2>&1 | Out-Null
    $ErrorActionPreference = $anterior
    if ($LASTEXITCODE -ne 0) { throw "No se pudo dar de alta a María en Trabajo Social." }
}

function Detener-Modulo([string]$nombre) {
    $tsArriba = $nombre -eq "trabajo-social" -and (docker ps -q -f name=^trabajo-social-local-api$)
    if (Test-Path (Archivo-Env $nombre)) {
        $argumentos = Compose $nombre
        # docker escribe su avance en stderr; con "Stop" PowerShell 5.1 lo tomaría como error.
        $anterior = $ErrorActionPreference
        $ErrorActionPreference = "Continue"
        docker @argumentos stop 2>&1 | Out-Null
        $ErrorActionPreference = $anterior
    }
    if ($tsArriba) { Cambiar-ModoTrabajoSocial "Simulado" }
    Write-Host "$nombre local detenido (los datos se conservan)."
}

if ($DetenerTodos) { foreach ($n in $modulos.Keys) { Detener-Modulo $n }; exit 0 }
if (-not $Modulo) { throw "Indique -Modulo ($($modulos.Keys -join ', ')) o -DetenerTodos." }
if ($Detener) { Detener-Modulo $Modulo; exit 0 }

$m = $modulos[$Modulo]
$codigo = Join-Path $raiz "externos\$($m.Repo)"
$archivoEnv = Archivo-Env $Modulo

Write-Host "1/4 Revisando que Expediente y Seguridad estén arriba..."
if (-not (Responde "http://localhost:5104/health" 3)) { throw "Expediente no responde en http://localhost:5104. Primero ejecute scripts/iniciar.ps1" }
if (-not (Responde "http://localhost:5089/.well-known/jwks.json" 3)) { throw "La Seguridad local no responde en http://localhost:5089. Primero ejecute scripts/iniciar.ps1" }
if (-not (Test-Path $datosSeguridad)) { throw "No se encontraron los datos de la Seguridad local ($datosSeguridad). Ejecute scripts/iniciar.ps1" }

Write-Host "2/4 Código del módulo (submódulo externos/$($m.Repo))..."
if (-not (Test-Path (Join-Path $codigo ".git"))) {
    git -C $raiz submodule update --init "externos/$($m.Repo)"
    if (-not (Test-Path (Join-Path $codigo ".git"))) { throw "No se pudo descargar el repositorio $($m.Repo)." }
}
# Algunos módulos traen sus propios submódulos (Imagenología compila con la librería de Seguridad).
if (Test-Path (Join-Path $codigo ".gitmodules")) {
    $anterior = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    git -C $codigo submodule update --init --recursive 2>&1 | Out-Null
    $ErrorActionPreference = $anterior
}

Write-Host "3/4 Variables del módulo (fuera del repositorio)..."
$datos = [IO.File]::ReadAllText($datosSeguridad) | ConvertFrom-Json
$secreto = ""
if ($m.Aplicacion) {
    $secreto = $datos.aplicaciones.($m.Aplicacion)
    if (-not $secreto) { throw "La Seguridad local no tiene la aplicación $($m.Aplicacion). Ejecute scripts/seguridad-local.ps1" }
}
New-Item -ItemType Directory -Force (Split-Path $archivoEnv) | Out-Null
$variables = @("# Generado por scripts/modulo-local.ps1. Solo para pruebas en esta máquina. NO subir a ningún repositorio.")
if ($Modulo -eq "urgencias") {
    $variables += @(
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
    foreach ($clave in $m.Contrasenas) {
        $valor = Leer-Valor $archivoEnv $clave
        if (-not $valor) { $valor = Nueva-Contrasena }
        $variables += "$clave=$valor"
    }
    foreach ($clave in $m.Llaves) {
        # Llaves de firma: al menos 64 caracteres.
        $valor = Leer-Valor $archivoEnv $clave
        if (-not $valor) { $valor = (Nueva-Contrasena) + (Nueva-Contrasena) + (Nueva-Contrasena) }
        $variables += "$clave=$valor"
    }
    if ($m.ContrasenaUsuarios) { $variables += "$($m.ContrasenaUsuarios)=$($datos.usuarios)" }
    if ($m.Secreto) { $variables += "$($m.Secreto)=$secreto" }
}
if ($m.Certificado) {
    $tls = Join-Path (Split-Path $archivoEnv) "tls"
    if (-not (Test-Path (Join-Path $tls "$($m.Certificado).crt"))) { Nuevo-Certificado $tls $m.Certificado }
    $variables += "IMG_TLS_DIR=$($tls -replace '\\', '/')"
}
[IO.File]::WriteAllLines($archivoEnv, [string[]]$variables, $utf8)

foreach ($proyecto in $m.Publicar) {
    Write-Host "    dotnet publish $proyecto..."
    dotnet publish (Join-Path $codigo $proyecto) -c Release -o (Join-Path $codigo "publish\$proyecto") -v q -nologo | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "No compiló $proyecto." }
}

Write-Host "4/4 Levantando $Modulo (la primera vez compila las imágenes y tarda varios minutos)..."
# Solo un módulo a la vez: la memoria de Docker en la laptop no alcanza para todos juntos.
foreach ($otro in $modulos.Keys) { if ($otro -ne $Modulo) { Detener-Modulo $otro | Out-Null } }
$argumentos = Compose $Modulo
$ErrorActionPreference = "Continue"
docker @argumentos up -d --build
$ErrorActionPreference = "Stop"
if ($LASTEXITCODE -ne 0) { throw "No se pudo levantar $Modulo. ¿Está levantado Expediente (red expediente-clinico_default)?" }
if ($Modulo -eq "trabajo-social") {
    Preparar-TrabajoSocial (Leer-Valor $archivoEnv "TS_SA_PASSWORD")
    Cambiar-ModoTrabajoSocial "Http"
}
for ($i = 0; $i -lt 120 -and -not (Responde $m.Url); $i++) { Start-Sleep 2 }
if (-not (Responde $m.Url)) { throw "$Modulo no respondió. Revise: docker logs $($m.Contenedor)" }

Write-Host ""
$pagina = if ($m.Pagina) { $m.Pagina } else { $m.Url -replace '/Login$', '/' }
Write-Host "Listo. $Modulo está en $pagina" -ForegroundColor Green
Write-Host "El recorrido para mostrarlo está en docs/PRESENTACION.md, sección 6.0."
