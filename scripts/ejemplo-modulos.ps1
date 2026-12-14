# Ejemplo real de integración: varios módulos del hospital envían información de UNA paciente a Expediente y
# después cada módulo consulta lo que le corresponde (CLAUDE.md 6.3). Sirve para ver el expediente "desde afuera".
#
# Requisitos: la API corriendo en http://localhost:5104 con el modo de pruebas locales activo (ver README).
# Uso:  powershell -ExecutionPolicy Bypass -File scripts/ejemplo-modulos.ps1
#       ... -Seguridad   usa tokens reales de la Seguridad local (antes: scripts/seguridad-local.ps1) en lugar de los
#                        tokens de prueba; así no hace falta el modo de pruebas locales.
param([string]$Api = "http://localhost:5104", [string]$UrlSeguridad = "http://localhost:5089", [switch]$Seguridad)

$ErrorActionPreference = "Stop"
$raiz = Split-Path -Parent $PSScriptRoot
$herramienta = Join-Path $raiz "tests/TAIH_ExpedienteClinico.TokensPrueba/TAIH_ExpedienteClinico.TokensPrueba.csproj"

if (-not $Seguridad) {
Write-Host "Preparando el generador de tokens de prueba..." -ForegroundColor DarkGray
dotnet build $herramienta -v q -nologo | Out-Null
$exe = Join-Path $raiz "tests/TAIH_ExpedienteClinico.TokensPrueba/bin/Debug/net10.0/TAIH_ExpedienteClinico.TokensPrueba.exe"
}

function Token([string]$rol, [string]$extra) {
    if ($extra) { return (& $exe $rol $extra 2>$null) } else { return (& $exe $rol 2>$null) }
}

$tokens = @{}
$modulos = "CE", "URG", "HOS", "QX", "IMG", "FAR", "TS"
if ($Seguridad) {
    Write-Host "Pidiendo tokens reales a Seguridad ($UrlSeguridad)..." -ForegroundColor DarkGray
    $datos = [IO.File]::ReadAllText((Join-Path $env:LOCALAPPDATA "TAIH_Expediente\seguridad-local\datos.json")) | ConvertFrom-Json
    foreach ($m in $modulos) {
        $cliente = "prueba-$($m.ToLowerInvariant())"
        $cuerpo = @{ grant_type = "client_credentials"; client_id = $cliente; client_secret = $datos.aplicaciones.$cliente }
        $tokens[$m] = (Invoke-RestMethod "$UrlSeguridad/connect/token" -Method Post -Body $cuerpo).access_token
    }
    $login = @{ nombreUsuario = "exp.medico"; password = $datos.usuarios } | ConvertTo-Json
    $tokens["MEDICO_EXP"] = (Invoke-RestMethod "$UrlSeguridad/api/auth/login" -Method Post -ContentType "application/json" -Body $login).data.attributes.accessToken
} else {
    foreach ($m in $modulos) { $tokens[$m] = Token "SERVICIO" $m }
    $tokens["MEDICO_EXP"] = Token "EXP_MEDICO"
}

# Llama a la API con el formato del contrato y devuelve estado + cuerpo, también en 4xx.
function Llamar([string]$quien, [string]$metodo, [string]$ruta, [string]$tipo = $null, $atributos = $null) {
    $parametros = @{ Method = $metodo; Uri = "$Api$ruta"; Headers = @{ Authorization = "Bearer $($tokens[$quien])" }; UseBasicParsing = $true }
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
        $lector = New-Object IO.StreamReader($resp.GetResponseStream(), [Text.Encoding]::UTF8)
        $texto = $lector.ReadToEnd()
        return @{ Estado = [int]$resp.StatusCode; Cuerpo = $(if ($texto) { $texto | ConvertFrom-Json } else { $null }) }
    }
}

function Titulo([string]$texto) { Write-Host ""; Write-Host "=== $texto ===" -ForegroundColor Cyan }
function Paso([string]$quien, [string]$texto, $r) {
    $color = if ($r.Estado -lt 300) { "Green" } elseif ($r.Estado -eq 403) { "Yellow" } else { "Red" }
    $extra = if ($r.Estado -ge 400 -and $r.Cuerpo.errors) { " -> " + $r.Cuerpo.errors[0].code } else { "" }
    Write-Host ("  [{0,-4}] {1,-52} {2}{3}" -f $quien, $texto, $r.Estado, $extra) -ForegroundColor $color
}

$sufijo = Get-Random -Minimum 100000 -Maximum 999999
$curp = "MADR$($sufijo)MDGRLSA1"
$hoy = Get-Date -Format "yyyyMMdd"
$medicoUrg = "b2c3d4e5-f6a7-4b8c-9d0e-1f2a3b4c5d6e"
$radiologo = "c3d4e5f6-a7b8-4c9d-8e1f-2a3b4c5d6e7f"

Titulo "1. Los módulos ENVÍAN información a Expediente"

# Urgencias abre el expediente (EXP-3): la paciente llega con dolor abdominal.
$r = Llamar "URG" POST "/api/pacientes" "paciente" @{
    moduloOrigen = "URG"; folioReferencia = "URG-$hoy-$sufijo"
    nombre = "Rosa"; apellidoPaterno = "Martínez"; apellidoMaterno = "Delgado"; curp = $curp
    fechaNacimiento = "1985-03-12"; sexo = "F"; grupoSanguineo = "O"; rh = "POSITIVO"; telefono = "6181234567"
}
Paso "URG" "Abre expediente (EXP-3)" $r
if ($r.Estado -ne 201) { Write-Host "No se pudo abrir el expediente; revise que la API y el modo de pruebas estén activos." -ForegroundColor Red; exit 1 }
$uuid = $r.Cuerpo.data.attributes.pacienteUuid
Write-Host ("         pacienteUuid {0} · expediente {1} · CURP {2}" -f $uuid, $r.Cuerpo.data.attributes.numeroExpediente, $curp)

$r = Llamar "URG" POST "/api/documentos-clinicos" "documentoClinico" @{
    moduloOrigen = "URG"; folioReferencia = "URG-$hoy-$sufijo-NI"; pacienteUuid = $uuid
    tipoDocumento = "NOTA_MEDICA"; tipoNota = "CONSULTA"; autorPersonalUuid = $medicoUrg; fechaHora = "2026-12-08T09:30:00"
    contenido = @{
        prioridadTriage = "AMARILLO"
        motivoConsulta = "Dolor en fosa ilíaca derecha de 12 horas, náusea y fiebre"
        signosVitales = @{ pesoKg = 64.5; tallaCm = 158; fechaToma = "2026-12-08T09:20:00"; presionSistolica = 118; presionDiastolica = 76; temperaturaC = 38.2; frecuenciaCardiaca = 102; saturacionO2 = 97 }
        exploracionFisica = "Dolor a la palpación en punto de McBurney, rebote positivo"
        diagnosticos = @(@{ codigoCie10 = "K35.8"; descripcion = "Apendicitis aguda"; tipo = "PRINCIPAL"; certeza = "PRESUNTIVO" })
        plan = "Ayuno, soluciones IV, solicitar ultrasonido abdominal e interconsulta a cirugía"
    }
}
Paso "URG" "Nota inicial de urgencias con signos y diagnóstico (EXP-5)" $r

$r = Llamar "IMG" POST "/api/documentos-adjuntos" "documentoAdjunto" @{
    moduloOrigen = "IMG"; folioReferencia = "IMG-2026-$sufijo"; pacienteUuid = $uuid
    tipoDocumento = "RESULTADO_IMAGENOLOGIA"; autorPersonalUuid = $radiologo; fechaDocumento = "2026-12-08"
    titulo = "Ultrasonido abdominal"; folioOrden = "IMG-2026-$sufijo"
    referenciaImagenes = @{ pacs = "PACS-DGO"; studyInstanceUid = "1.2.840.113619.2.55.$sufijo" }
    contenido = @{ estudio = "Ultrasonido abdominal"; estado = "INFORMADA"
        informe = @{ hallazgos = "Apéndice no compresible de 9 mm con líquido periapendicular"; impresion = "Compatible con apendicitis aguda"; firmadoEn = "2026-12-08T11:05:00" } }
    archivo = $null
}
Paso "IMG" "Resultado de ultrasonido INFORMADO (EXP-6)" $r

$r = Llamar "QX" POST "/api/documentos-clinicos" "documentoClinico" @{
    moduloOrigen = "QX"; folioReferencia = "QX-2026-$sufijo-ANESTESICA"; pacienteUuid = $uuid
    tipoDocumento = "NOTA_ANESTESICA"; autorPersonalUuid = $medicoUrg; fechaHora = "2026-12-08T14:00:00"
    contenido = @{ tipoAnestesia = "Bloqueo neuroaxial"; asa = "II"; incidentes = "Ninguno" }
}
Paso "QX" "Nota anestésica (EXP-5)" $r

$r = Llamar "QX" POST "/api/documentos-clinicos" "documentoClinico" @{
    moduloOrigen = "QX"; folioReferencia = "QX-2026-$sufijo-POSTOP"; pacienteUuid = $uuid
    tipoDocumento = "NOTA_POSTOPERATORIA"; autorPersonalUuid = $medicoUrg; fechaHora = "2026-12-08T16:10:00"
    contenido = @{ procedimiento = "Apendicectomía laparoscópica"; hallazgos = "Apéndice inflamado sin perforación"
        diagnosticos = @(@{ codigoCie10 = "K35.8"; descripcion = "Apendicitis aguda"; tipo = "PRINCIPAL"; certeza = "DEFINITIVO" }) }
}
Paso "QX" "Nota postoperatoria con diagnóstico definitivo (EXP-5)" $r

$r = Llamar "HOS" POST "/api/documentos-clinicos" "documentoClinico" @{
    moduloOrigen = "HOS"; folioReferencia = "HOS-DC-2026-$sufijo"; pacienteUuid = $uuid
    tipoDocumento = "RESUMEN_ESTANCIA"; autorPersonalUuid = $medicoUrg; fechaHora = "2026-12-10T12:00:00"
    contenido = @{ fechaIngreso = "2026-12-08"; fechaEgreso = "2026-12-10"; evolucion = "Tolera vía oral, herida limpia"
        signosVitales = @{ pesoKg = 63.8; fechaToma = "2026-12-10T07:00:00"; temperaturaC = 36.6 }
        indicacionesEgreso = "Ceftriaxona 1 g IV cada 24 h por 2 días más, dieta blanda, cita en 7 días" }
}
Paso "HOS" "Resumen de estancia al egreso (EXP-5)" $r

$r = Llamar "MEDICO_EXP" POST "/api/pacientes/$uuid/alergias" "alergia" @{ sustancia = "Penicilina"; reaccion = "Urticaria y disnea"; gravedad = "GRAVE" }
Paso "EXP" "Médico de Expediente registra alergia GRAVE" $r

$r = Llamar "URG" POST "/api/documentos-clinicos" "documentoClinico" @{
    moduloOrigen = "URG"; folioReferencia = "URG-$hoy-$sufijo-NI"; pacienteUuid = $uuid
    tipoDocumento = "NOTA_MEDICA"; tipoNota = "CONSULTA"; autorPersonalUuid = $medicoUrg; fechaHora = "2026-12-08T09:30:00"; contenido = @{ reintento = $true }
}
Paso "URG" "Reintento de la misma nota (idempotencia: 200)" $r
$r = Llamar "IMG" POST "/api/documentos-clinicos" "documentoClinico" @{
    moduloOrigen = "IMG"; folioReferencia = "IMG-X-$sufijo"; pacienteUuid = $uuid; tipoDocumento = "NOTA_MEDICA"; tipoNota = "CONSULTA"
    autorPersonalUuid = $radiologo; fechaHora = "2026-12-08T10:00:00"; contenido = @{ x = 1 }
}
Paso "IMG" "Intenta escribir una nota médica (no le toca)" $r

Titulo "2. Cómo VE cada módulo el expediente"

$r = Llamar "CE" GET "/api/pacientes?curp=$curp"
Paso "CE" "Busca por CURP (EXP-1)" $r
$r.Cuerpo.data.attributes | Format-Table pacienteUuid, numeroExpediente, nombreCompleto, fechaNacimiento, sexo -AutoSize | Out-String | Write-Host

foreach ($m in "CE", "TS") {
    $r = Llamar $m GET "/api/pacientes/$uuid"
    Paso $m "Ficha del paciente (EXP-2)" $r
    $f = $r.Cuerpo.data.attributes
    $contacto = if ($f.contacto) { $f.contacto | ConvertTo-Json -Compress } else { "null" }
    $tieneDomicilio = [bool]($f.PSObject.Properties.Name -contains "domicilio")
    Write-Host ("         nombre: {0} {1} · estado: {2} · contacto: {3} · domicilio incluido: {4}" -f $f.nombre, $f.apellidoPaterno, $f.estadoExpediente, $contacto, $tieneDomicilio)
}

foreach ($m in "FAR", "QX", "TS") {
    $r = Llamar $m GET "/api/pacientes/$uuid/resumen-clinico"
    Paso $m "Resumen clínico y alertas (EXP-4)" $r
    if ($r.Estado -eq 200) {
        $s = $r.Cuerpo.data.attributes
        Write-Host ("         {0} años · {1} {2} · {3} kg ({4}) · {5} cm" -f $s.edadAnios, $s.grupoSanguineo, $s.rh, $s.pesoKg, $s.fechaMedicionPeso, $s.tallaCm)
        Write-Host ("         alergias: {0}" -f (($s.alergias | ForEach-Object { "$($_.sustancia) ($($_.gravedad))" }) -join ", "))
        Write-Host ("         diagnósticos vigentes: {0}" -f (($s.diagnosticosVigentes | ForEach-Object { "$($_.codigoCie10) $($_.descripcion) $($_.fecha)" }) -join ", "))
        Write-Host ("         última atención: {0} en {1}" -f $s.ultimaAtencion.fecha, $s.ultimaAtencion.moduloOrigen)
    }
}

foreach ($m in "CE", "QX", "FAR") {
    $r = Llamar $m GET "/api/pacientes/$uuid/documentos"
    Paso $m "Documentos que puede leer (EXP-9)" $r
    foreach ($d in $r.Cuerpo.data.attributes) {
        Write-Host ("         {0}  {1,-24} de {2,-4} {3}" -f $d.folioDocumento, $d.tipoDocumento, $d.moduloOrigen, $(if ($d.fechaHora) { $d.fechaHora } else { $d.fechaDocumento }))
    }
}

$r = Llamar "CE" GET "/api/pacientes/$uuid/documentos?tipoDocumento=RESULTADO_IMAGENOLOGIA"
$informe = $r.Cuerpo.data.attributes[0].contenido.informe
Paso "CE" "Lee el resultado completo de Imagenología" $r
Write-Host ("         impresión: {0}" -f $informe.impresion)

Titulo "3. Para verlo en el frontend (http://localhost:5105)"
Write-Host "  Con Seguridad configurada: entre como exp.medico. Sin ella, con un token de médico:  dotnet run --project tests/TAIH_ExpedienteClinico.TokensPrueba -- EXP_MEDICO"
Write-Host "  Busque la CURP $curp y abra Resumen, Documentos, Diagnósticos e Historial de atenciones."
