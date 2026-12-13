# Demostración del módulo para la revisión: réplica de MongoDB, CQRS con MediatR y reglas del contrato, paso a paso.
# Cada paso espera Enter para poder explicarlo.
#
# Antes:  powershell -ExecutionPolicy Bypass -File scripts/iniciar.ps1
# Uso:    powershell -ExecutionPolicy Bypass -File scripts/demo.ps1
#         ... -Falla        además apaga el nodo primario de Mongo y muestra que otro toma su lugar
#         ... -SinPausas    corre todo seguido (para probarla antes)
param([switch]$Falla, [switch]$SinPausas, [string]$Api = "http://localhost:5104")

$ErrorActionPreference = "Stop"
$raiz = Split-Path -Parent $PSScriptRoot
$contenedor = "expediente-mongo"
$puertos = 27017, 27018, 27019

function Titulo([string]$texto) { Write-Host ""; Write-Host "=== $texto ===" -ForegroundColor Cyan }
function Nota([string]$texto) { Write-Host "  $texto" -ForegroundColor DarkGray }
function Pausa { if (-not $SinPausas) { Read-Host "  (Enter para seguir)" | Out-Null } }

function Mongo([int]$puerto, [string]$codigo) {
    # cmd une stderr a la salida sin que PowerShell 5.1 lo tome como error.
    $codigo = $codigo.Replace('"', '\"')
    return (cmd /c "docker exec $contenedor mongosh --port $puerto --quiet --eval ""$codigo"" 2>&1")
}

function Estado-Replica {
    $texto = Mongo 27017 "try { rs.status().members.forEach(m => print(m.name + ' ' + m.stateStr)) } catch (e) { print('27017 no responde') }"
    if (($texto -join " ") -match "no responde|ECONNREFUSED|MongoNetworkError") { $texto = Mongo 27018 "rs.status().members.forEach(m => print(m.name + ' ' + m.stateStr))" }
    foreach ($linea in $texto) {
        $color = if ($linea -match "PRIMARY") { "Green" } elseif ($linea -match "SECONDARY") { "White" } else { "Yellow" }
        Write-Host "  $linea" -ForegroundColor $color
    }
}

function Primario {
    foreach ($p in $puertos) {
        if ((Mongo $p "print(db.hello().isWritablePrimary)") -match "true") { return $p }
    }
    return $null
}

function Llamar([string]$token, [string]$metodo, [string]$ruta, [string]$tipo = $null, $atributos = $null) {
    $parametros = @{ Method = $metodo; Uri = "$Api$ruta"; Headers = @{ Authorization = "Bearer $token" }; UseBasicParsing = $true }
    if ($atributos) {
        $json = @{ data = @{ type = $tipo; attributes = $atributos } } | ConvertTo-Json -Depth 10
        $parametros.Body = [Text.Encoding]::UTF8.GetBytes($json)
        $parametros.ContentType = "application/json; charset=utf-8"
    }
    try {
        $r = Invoke-WebRequest @parametros
        $texto = [Text.Encoding]::UTF8.GetString($r.RawContentStream.ToArray())
        return @{ Estado = [int]$r.StatusCode; Cuerpo = ($texto | ConvertFrom-Json) }
    } catch {
        $resp = $_.Exception.Response
        if (-not $resp) { throw }
        $texto = (New-Object IO.StreamReader($resp.GetResponseStream(), [Text.Encoding]::UTF8)).ReadToEnd()
        return @{ Estado = [int]$resp.StatusCode; Cuerpo = $(if ($texto) { $texto | ConvertFrom-Json } else { $null }) }
    }
}

function Resultado($r, [string]$texto) {
    $color = if ($r.Estado -lt 300) { "Green" } elseif ($r.Estado -lt 500) { "Yellow" } else { "Red" }
    $error = if ($r.Estado -ge 400 -and $r.Cuerpo.errors) { " -> $($r.Cuerpo.errors[0].code): $($r.Cuerpo.errors[0].detail)" } else { "" }
    Write-Host ("  {0}  HTTP {1}{2}" -f $texto, $r.Estado, $error) -ForegroundColor $color
}

# ---------- Preparación ----------
try { Invoke-WebRequest "$Api/health" -UseBasicParsing -TimeoutSec 5 | Out-Null }
catch { throw "La API no responde en $Api. Corra primero: powershell -ExecutionPolicy Bypass -File scripts/iniciar.ps1" }

Write-Host "Preparando tokens de prueba..." -ForegroundColor DarkGray
$herramienta = Join-Path $raiz "tests\TAIH_ExpedienteClinico.TokensPrueba"
dotnet build $herramienta -v q -nologo | Out-Null
$exe = Join-Path $herramienta "bin\Debug\net10.0\TAIH_ExpedienteClinico.TokensPrueba.exe"
$urg = & $exe SERVICIO URG 2>$null
$ts = & $exe SERVICIO TS 2>$null
$medico = & $exe EXP_MEDICO 2>$null

$sufijo = Get-Random -Minimum 100000 -Maximum 999999
$curp = "DEMO$($sufijo)HDGRLSA1"

# ---------- 1. Réplica ----------
Titulo "1. Réplica: MongoDB con 3 nodos (replica set rs0)"
Nota "Un nodo PRIMARIO recibe las escrituras y dos SECUNDARIOS guardan una copia. Las consultas se leen de los secundarios."
Estado-Replica
Pausa

# ---------- 2. Command ----------
Titulo "2. Escritura (Command de MediatR -> nodo primario)"
Nota "Urgencias abre un expediente: POST /api/pacientes. Lo atiende AbrirExpedienteCommand."
$abrir = @{
    moduloOrigen = "URG"; folioReferencia = "URG-DEMO-$sufijo"; nombre = "Pedro"; apellidoPaterno = "Demo"; apellidoMaterno = "Revisión"
    curp = $curp; fechaNacimiento = "1985-05-20"; sexo = "M"; grupoSanguineo = "O"; rh = "POSITIVO"; telefono = "6181234567"
}
$r = Llamar $urg POST "/api/pacientes" "paciente" $abrir
Resultado $r "Abrir expediente"
$uuid = $r.Cuerpo.data.attributes.pacienteUuid
Nota "pacienteUuid $uuid · expediente $($r.Cuerpo.data.attributes.numeroExpediente)"
$r = Llamar $urg POST "/api/pacientes" "paciente" $abrir
Resultado $r "El mismo envío repetido (idempotencia: responde 200, no lo duplica)"
Pausa

# ---------- 3. Copias ----------
Titulo "3. La copia llegó a los tres nodos"
foreach ($p in $puertos) {
    $rol = if ((Mongo $p "print(db.hello().isWritablePrimary)") -match "true") { "primario  " } else { "secundario" }
    $n = Mongo $p "db.getMongo().setReadPref('primaryPreferred'); print(db.getSiblingDB('hospital_expediente').pacientes.countDocuments({ curp: '$curp' }))"
    Write-Host "  localhost:$p ($rol): $($n -join '') paciente(s) con la CURP $curp"
}
Pausa

# ---------- 4. Query ----------
Titulo "4. Lectura (Query de MediatR -> nodo secundario)"
Nota "GET /api/pacientes?curp=... lo atiende BuscarPacientesQuery, que lee de la réplica."
$r = Llamar $urg GET "/api/pacientes?curp=$curp"
Resultado $r "Buscar paciente"
Nota "Encontrado: $($r.Cuerpo.data.attributes[0].nombreCompleto)"
$documento = @{
    moduloOrigen = "URG"; folioReferencia = "URG-DEMO-$sufijo-NI"; pacienteUuid = $uuid; tipoDocumento = "NOTA_MEDICA"; tipoNota = "CONSULTA"
    autorPersonalUuid = "b2c3d4e5-f6a7-4b8c-9d0e-1f2a3b4c5d6e"; fechaHora = (Get-Date -Format "yyyy-MM-ddTHH:mm:00")
    contenido = @{ motivoConsulta = "Dolor torácico"; signosVitales = @{ pesoKg = 80; tallaCm = 175; frecuenciaCardiaca = 95 }
        diagnosticos = @(@{ codigoCie10 = "I21.9"; descripcion = "Infarto agudo de miocardio"; tipo = "PRINCIPAL"; certeza = "PRESUNTIVO" }) }
}
Resultado (Llamar $urg POST "/api/documentos-clinicos" "documentoClinico" $documento) "Urgencias manda una nota médica"
$r = Llamar $medico GET "/api/pacientes/$uuid/resumen-clinico"
Resultado $r "El médico consulta el resumen clínico"
$c = $r.Cuerpo.data.attributes
Nota "Peso $($c.pesoKg) kg · talla $($c.tallaCm) cm · diagnóstico vigente: $($c.diagnosticosVigentes[0].descripcion)"
Pausa

# ---------- 5. Behaviors ----------
Titulo "5. Pipeline de MediatR: validación, permisos y registro"
Nota "Antes de cada handler pasan los behaviors: Autorización (403), Validación (400) y Registro (log)."
$malo = $abrir.Clone(); $malo.folioReferencia = "URG-DEMO-$sufijo-X"; $malo.curp = "CURP-INVALIDA"
Resultado (Llamar $urg POST "/api/pacientes" "paciente" $malo) "CURP mal escrita (ValidacionBehavior)"
Resultado (Llamar $ts GET "/api/pacientes/$uuid/resumen-clinico") "Trabajo Social pide datos clínicos (AutorizacionBehavior)"
Resultado (Llamar "token-falso" GET "/api/pacientes?curp=$curp") "Sin token válido (autenticación)"
Nota "Lo que escribió RegistroBehavior en el log de la API:"
(cmd /c "docker logs --tail 80 expediente-clinico-api-1 2>&1") | Select-String -Pattern "(Command|Query) (OK|rechazada)" |
    Select-Object -Last 8 | ForEach-Object { Write-Host "    $($_.Line.Trim())" }
Pausa

# ---------- 6. Falla ----------
if ($Falla) {
    Titulo "6. Falla del nodo primario"
    $primario = Primario
    Nota "Se apaga el primario (localhost:$primario). Los otros dos eligen un nuevo primario (puede tardar hasta ~40 s)."
    Mongo $primario "db.adminCommand({ shutdown: 1, force: true })" | Out-Null
    $nuevo = $null
    for ($i = 0; $i -lt 40 -and -not $nuevo; $i++) {
        Start-Sleep 2
        $nuevo = (Primario)
        if ($nuevo -eq $primario) { $nuevo = $null }
    }
    Estado-Replica
    if ($nuevo) { Nota "Nuevo primario: localhost:$nuevo" } else { Write-Host "  Aún no hay primario nuevo; espere unos segundos." -ForegroundColor Yellow }
    $abrir2 = $abrir.Clone(); $abrir2.folioReferencia = "URG-DEMO-$sufijo-B"; $abrir2.curp = "DEMO$($sufijo)HDGRLSB2"; $abrir2.nombre = "Pablo"
    Resultado (Llamar $urg POST "/api/pacientes" "paciente" $abrir2) "La API sigue guardando con un nodo menos"
    Nota "Se vuelve a encender el nodo apagado; regresa como secundario y se pone al día solo."
    cmd /c "docker exec $contenedor mongod --replSet rs0 --port $primario --bind_ip_all --dbpath /data/rs/$primario --fork --logpath /data/rs/$primario.log 2>&1" | Out-Null
    Start-Sleep 5
    Estado-Replica
}

Write-Host ""
Write-Host "Fin de la demostración. Página: http://localhost:5105 (pacientes con CURP que empieza con DEMO)." -ForegroundColor Cyan
