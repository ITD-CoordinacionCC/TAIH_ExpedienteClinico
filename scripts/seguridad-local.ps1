# Levanta Seguridad en esta máquina para probar Expediente con tokens e inicio de sesión reales, mientras no haya un
# ambiente común en red. Hace lo mismo que los scripts de TAIH_Seguridad (que requieren PowerShell 7 y PostgreSQL):
#   1. PostgreSQL en un contenedor propio (127.0.0.1:5433) con el esquema de Seguridad.
#   2. La API de Seguridad en http://localhost:5089.
#   3. Los roles EXP_*, un usuario de prueba por rol, y las aplicaciones (Expediente y los módulos que nos llaman).
#   4. SEG_CLIENT_SECRET de Expediente en .env (ignorado por git).
#
# Todas las contraseñas y llaves se generan al azar y quedan FUERA del repositorio:
#   %LOCALAPPDATA%\TAIH_Expediente\seguridad-local
#
# Uso:  powershell -ExecutionPolicy Bypass -File scripts/seguridad-local.ps1            (se puede repetir)
#       powershell -ExecutionPolicy Bypass -File scripts/seguridad-local.ps1 -Detener
param([switch]$Detener)

$ErrorActionPreference = "Stop"
$raiz = Split-Path -Parent $PSScriptRoot
$seguridad = Join-Path $raiz "externos\TAIH_Seguridad"
$carpeta = Join-Path $env:LOCALAPPDATA "TAIH_Expediente\seguridad-local"
$archivoDatos = Join-Path $carpeta "datos.json"
$archivoPid = Join-Path $carpeta "api.pid"
$url = "http://localhost:5089"
$contenedor = "seguridad-local-pg"
$utf8 = New-Object Text.UTF8Encoding($false)

function Obtener-Contenedor([switch]$Todos) {
    if ($Todos) { return (docker ps -a --filter "name=^$contenedor$" --format "{{.Names}}") }
    return (docker ps --filter "name=^$contenedor$" --format "{{.Names}}")
}

if ($Detener) {
    if (Test-Path $archivoPid) {
        $proceso = Get-Process -Id (Get-Content $archivoPid) -ErrorAction SilentlyContinue
        # Solo si sigue siendo el proceso que inició este script.
        if ($proceso -and $proceso.ProcessName -eq "dotnet") { Stop-Process -Id $proceso.Id -Force }
        Remove-Item $archivoPid
    }
    if (Obtener-Contenedor) { docker stop $contenedor | Out-Null }
    Write-Host "Seguridad local detenida (los datos se conservan)."
    exit 0
}

if (-not (Test-Path (Join-Path $seguridad "src"))) { git -C $raiz submodule update --init externos/TAIH_Seguridad; if (-not (Test-Path (Join-Path $seguridad "src"))) { throw "No se pudo descargar Seguridad (submódulo externos/TAIH_Seguridad). Revise su acceso al repositorio TAIH_Seguridad." } }
New-Item -ItemType Directory -Force $carpeta | Out-Null

function Nuevo-Secreto {
    $bytes = New-Object byte[] 24
    $azar = [Security.Cryptography.RandomNumberGenerator]::Create()
    $azar.GetBytes($bytes); $azar.Dispose()
    return [Convert]::ToBase64String($bytes).Replace("+", "x").Replace("/", "y")
}

function Guardar-Datos { [IO.File]::WriteAllText($archivoDatos, ($script:datos | ConvertTo-Json -Depth 5), $utf8) }

$datos = @{ baseDatos = (Nuevo-Secreto); admin = (Nuevo-Secreto); usuarios = (Nuevo-Secreto); aplicaciones = @{} }
if (Test-Path $archivoDatos) {
    $previo = [IO.File]::ReadAllText($archivoDatos) | ConvertFrom-Json
    $datos.baseDatos = $previo.baseDatos; $datos.admin = $previo.admin; $datos.usuarios = $previo.usuarios
    foreach ($p in $previo.aplicaciones.PSObject.Properties) { $datos.aplicaciones[$p.Name] = $p.Value }
}
Guardar-Datos

Write-Host "1/4 Base de datos de Seguridad..."
if (-not (Obtener-Contenedor -Todos)) {
    docker run -d --name $contenedor -e "POSTGRES_PASSWORD=$($datos.baseDatos)" -e POSTGRES_DB=hospital_seguridad `
        -p 127.0.0.1:5433:5432 -v seguridad-local-pg:/var/lib/postgresql/data --memory 256m postgres:15-alpine | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "No se pudo crear el contenedor de PostgreSQL. ¿Está abierto Docker Desktop?" }
} elseif (-not (Obtener-Contenedor)) { docker start $contenedor | Out-Null }

$lista = $false
for ($i = 0; $i -lt 60 -and -not $lista; $i++) {
    docker exec $contenedor pg_isready -h 127.0.0.1 -U postgres -d hospital_seguridad | Out-Null
    $lista = ($LASTEXITCODE -eq 0)
    if (-not $lista) { Start-Sleep 2 }
}
if (-not $lista) { throw "PostgreSQL no respondió." }
docker cp (Join-Path $seguridad "scripts\hospital_seguridad_migrations.sql") "${contenedor}:/tmp/esquema.sql" | Out-Null
docker exec $contenedor psql -U postgres -d hospital_seguridad -v ON_ERROR_STOP=1 -q -c "SET client_min_messages = warning" -f /tmp/esquema.sql | Out-Null
if ($LASTEXITCODE -ne 0) { throw "No se pudo aplicar el esquema de Seguridad." }

function Probar-Seguridad {
    try { return (Invoke-WebRequest "$url/.well-known/jwks.json" -UseBasicParsing -TimeoutSec 5).StatusCode -eq 200 } catch { return $false }
}

Write-Host "2/4 API de Seguridad en $url..."
if (-not (Probar-Seguridad)) {
    $llave = Join-Path $carpeta "jwt-privada.pem"
    if (-not (Test-Path $llave)) {
        $openssl = Join-Path $env:ProgramFiles "Git\usr\bin\openssl.exe"
        if (-not (Test-Path $openssl)) { throw "No se encontró openssl (viene con Git para Windows): $openssl" }
        $argumentos = "genpkey -quiet -algorithm RSA -pkeyopt rsa_keygen_bits:3072 -out `"$llave`""
        $p = Start-Process $openssl -ArgumentList $argumentos -Wait -PassThru -WindowStyle Hidden
        if ($p.ExitCode -ne 0 -or -not (Test-Path $llave)) { throw "No se pudo generar la llave de Seguridad." }
    }
    $proyecto = Join-Path $seguridad "src\TAIH.Seguridad.Api"
    dotnet build $proyecto -v q -nologo | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "No compiló la API de Seguridad." }

    $variables = @{
        ASPNETCORE_ENVIRONMENT        = "Development"
        ASPNETCORE_URLS               = $url
        ConnectionStrings__Seguridad  = "Host=127.0.0.1;Port=5433;Database=hospital_seguridad;Username=postgres;Password=$($datos.baseDatos)"
        Jwt__PrivateKeyPath           = $llave
        BootstrapAdmin__NombreUsuario = "admin.seg"
        BootstrapAdmin__PersonalUuid  = "e1f2a3b4-c5d6-4e7f-8a9b-0c1d2e3f4a5b"
        BootstrapAdmin__Password      = $datos.admin
    }
    foreach ($v in $variables.Keys) { Set-Item "Env:$v" $variables[$v] }
    try {
        $dll = Join-Path $proyecto "bin\Debug\net10.0\TAIH.Seguridad.Api.dll"
        $p = Start-Process dotnet -ArgumentList "`"$dll`"" -WorkingDirectory $proyecto -WindowStyle Hidden -PassThru `
            -RedirectStandardOutput (Join-Path $carpeta "api.log") -RedirectStandardError (Join-Path $carpeta "api-error.log")
        [IO.File]::WriteAllText($archivoPid, "$($p.Id)")
    } finally { foreach ($v in $variables.Keys) { Remove-Item "Env:$v" } }

    for ($i = 0; $i -lt 60 -and -not (Probar-Seguridad); $i++) { Start-Sleep 2 }
    if (-not (Probar-Seguridad)) { throw "Seguridad no arrancó. Revise $carpeta\api.log" }
}

# Devuelve estado y cuerpo, también en 4xx.
function Llamar([string]$metodo, [string]$ruta, $cuerpo, $cabeceras = @{}) {
    $parametros = @{ Method = $metodo; Uri = "$url$ruta"; Headers = $cabeceras; UseBasicParsing = $true; ContentType = "application/json; charset=utf-8" }
    if ($cuerpo) { $parametros.Body = [Text.Encoding]::UTF8.GetBytes(($cuerpo | ConvertTo-Json -Depth 5)) }
    try {
        $r = Invoke-WebRequest @parametros
        return @{ Estado = [int]$r.StatusCode; Cuerpo = ($r.Content | ConvertFrom-Json) }
    } catch {
        if (-not $_.Exception.Response) { throw }
        return @{ Estado = [int]$_.Exception.Response.StatusCode; Cuerpo = $null }
    }
}

Write-Host "3/4 Roles, usuarios y aplicaciones..."
$login = Llamar POST "/api/auth/login" @{ nombreUsuario = "admin.seg"; password = $datos.admin }
if ($login.Estado -ne 200) { throw "No se pudo entrar a Seguridad como admin.seg ($($login.Estado))." }
$cabeceras = @{ Authorization = "Bearer $($login.Cuerpo.data.attributes.accessToken)" }

function Verificar($r, [string]$que) { if ($r.Estado -notin 200, 201, 409) { throw "Seguridad respondió $($r.Estado) al crear $que." } }

$roles = [ordered]@{
    REGISTRO    = @("Registro", "d4e5f6a7-b8c9-4d0e-8f1a-2b3c4d5e6f70")
    MEDICO      = @("Médico", "b2c3d4e5-f6a7-4b8c-9d0e-1f2a3b4c5d6e")
    ENFERMERIA  = @("Enfermería", "a7b8c9d0-e1f2-4a3b-8c4d-5e6f7a8b9c0d")
    RESPONSABLE = @("Responsable del expediente", "f6a7b8c9-d0e1-4f2a-8b3c-4d5e6f7a8b9c")
    ADMIN       = @("Administrador de Expediente Clínico", "b8c9d0e1-f2a3-4b4c-8d5e-6f7a8b9c0d1e")
}
foreach ($rol in $roles.Keys) {
    Verificar (Llamar POST "/api/roles" @{ modulo = "EXP"; codigo = $rol; nombre = $roles[$rol][0] } $cabeceras) "el rol EXP_$rol"
    Verificar (Llamar POST "/api/usuarios" @{
        personalUuid = $roles[$rol][1]; nombreUsuario = "exp.$($rol.ToLowerInvariant())"; password = $datos.usuarios
        roles = @(@{ modulo = "EXP"; codigo = $rol })
    } $cabeceras) "el usuario exp.$($rol.ToLowerInvariant())"
}
# Un usuario de otro módulo, para comprobar que no puede entrar a Expediente.
Verificar (Llamar POST "/api/roles" @{ modulo = "CE"; codigo = "MEDICO"; nombre = "Médico" } $cabeceras) "el rol CE_MEDICO"
Verificar (Llamar POST "/api/usuarios" @{
    personalUuid = "c9d0e1f2-a3b4-4c5d-8e6f-7a8b9c0d1e2f"; nombreUsuario = "ce.medico"; password = $datos.usuarios
    roles = @(@{ modulo = "CE"; codigo = "MEDICO" })
} $cabeceras) "el usuario ce.medico"

# $pagina: dirección de la página que entra por SSO (vacía = solo token de servicio).
function Registrar-Aplicacion([string]$clientId, [string]$modulo, [string]$pagina = "", [string]$nombre = "") {
    $sso = [bool]$pagina
    if (-not $nombre) { $nombre = "Pruebas $modulo" }
    $app = @{
        clientId = $clientId; nombre = $nombre; modulo = $modulo; tipo = "CONFIDENCIAL"
        permiteClientCredentials = $true; permiteAuthorizationCode = $sso; urisRetorno = @(); urisCierreSesion = @(); urlInicio = $null
    }
    if ($sso) {
        $app.urisRetorno = @("$pagina/signin-oidc")
        $app.urisCierreSesion = @("$pagina/signout-callback-oidc")
        $app.urlInicio = "$pagina/"
    }
    $r = Llamar POST "/api/aplicaciones" $app $cabeceras
    if ($r.Estado -eq 409 -and -not $datos.aplicaciones[$clientId]) { $r = Llamar POST "/api/aplicaciones/$clientId/secreto" $null $cabeceras }
    Verificar $r "la aplicación $clientId"
    if ($r.Cuerpo.data.clientSecret) { $datos.aplicaciones[$clientId] = $r.Cuerpo.data.clientSecret; Guardar-Datos }
}
Registrar-Aplicacion "expediente" "EXP" "http://localhost:5105" "Expediente Clínico"
foreach ($m in "CE", "URG", "HOS", "QX", "IMG", "FAR", "TS") { Registrar-Aplicacion "prueba-$($m.ToLowerInvariant())" $m }

# Módulos de otros equipos que se levantan en esta laptop con scripts/modulo-local.ps1 y cuya página entra por SSO.
# Quirófano: su aplicación qx-web (SSO en http://localhost:5207) y un usuario con todos sus roles.
$rolesQuirofano = [ordered]@{ JEFE = "Jefe de quirófano"; CIRUJANO = "Cirujano"; ANESTESIOLOGO = "Anestesiólogo"; ENFERMERIA = "Enfermería quirúrgica" }
foreach ($rol in $rolesQuirofano.Keys) {
    Verificar (Llamar POST "/api/roles" @{ modulo = "QX"; codigo = $rol; nombre = $rolesQuirofano[$rol] } $cabeceras) "el rol QX_$rol"
}
Verificar (Llamar POST "/api/usuarios" @{
    personalUuid = "d1e2f3a4-b5c6-4d7e-8f9a-0b1c2d3e4f5a"; nombreUsuario = "qx.cirujano"; password = $datos.usuarios
    roles = @($rolesQuirofano.Keys | ForEach-Object { @{ modulo = "QX"; codigo = $_ } })
} $cabeceras) "el usuario qx.cirujano"
Registrar-Aplicacion "qx-web" "QX" "http://localhost:5207" "Quirófano (laptop)"

Write-Host "4/4 Secreto de Expediente en .env..."
$archivoEnv = Join-Path $raiz ".env"
if (-not (Test-Path $archivoEnv)) { Copy-Item (Join-Path $raiz ".env.example") $archivoEnv }
$lineas = @([IO.File]::ReadAllLines($archivoEnv) | Where-Object { $_ -notmatch "^SEG_CLIENT_SECRET=" })
[IO.File]::WriteAllLines($archivoEnv, [string[]]($lineas + "SEG_CLIENT_SECRET=$($datos.aplicaciones['expediente'])"), $utf8)

Write-Host ""
Write-Host "Listo. Seguridad está en $url" -ForegroundColor Green
Write-Host "Usuarios: exp.registro, exp.medico, exp.enfermeria, exp.responsable, exp.admin (y ce.medico, que NO debe poder entrar)"
Write-Host "Para Quirófano en la laptop (scripts/modulo-local.ps1 -Modulo quirofano): qx.cirujano"
Write-Host "La contraseña de todos está en $archivoDatos, en el campo `"usuarios`"."
Write-Host "Ahora aplique el cambio: docker compose -f docker-compose.yml -f docker-compose.completo.yml up -d"
Write-Host "y abra http://localhost:5105"
