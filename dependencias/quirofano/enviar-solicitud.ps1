# Manda a Quirófano (levantado con scripts/modulo-local.ps1 -Modulo quirofano) una solicitud de cirugía para María,
# como lo haría Urgencias: token de servicio de la Seguridad local (aplicación prueba-urg) y POST a su API externa.
# En la página de Quirófano la solicitud aparece para programarla; las notas que se registren en esa cirugía
# (anestésica, postoperatoria, incidencias) llegan a Expediente.
#
#   powershell -ExecutionPolicy Bypass -File dependencias/quirofano/enviar-solicitud.ps1
param([string]$PacienteUuid = "a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d")

$ErrorActionPreference = "Stop"
$datos = [IO.File]::ReadAllText((Join-Path $env:LOCALAPPDATA "TAIH_Expediente\seguridad-local\datos.json")) | ConvertFrom-Json
$secreto = $datos.aplicaciones."prueba-urg"
if (-not $secreto) { throw "La Seguridad local no tiene la aplicación prueba-urg. Ejecute scripts/seguridad-local.ps1" }

$token = (Invoke-RestMethod "http://localhost:5089/connect/token" -Method Post -ContentType "application/x-www-form-urlencoded" `
    -Body @{ grant_type = "client_credentials"; client_id = "prueba-urg"; client_secret = $secreto }).access_token

$folio = "URG-" + (Get-Date -Format "yyyyMMdd") + "-" + (Get-Random -Minimum 10000000 -Maximum 99999999)
$cuerpo = @{ data = @{ type = "solicitudCirugia"; attributes = @{
    moduloOrigen = "URG"; folioReferencia = $folio; claveOrigen = [guid]::NewGuid().ToString()
    pacienteUuid = $PacienteUuid; medicoSolicitanteUuid = "b2c3d4e5-f6a7-4b8c-9d0e-1f2a3b4c5d6e"
    claveProcedimiento = "PRC-001"; diagnostico = "Apendicitis aguda"; cie10 = "K35.8"; tipoCirugia = "URGENTE"
    edadPaciente = 36; pacienteEmbarazada = $false; requiereSangre = $false } } } | ConvertTo-Json -Depth 5

$respuesta = Invoke-RestMethod "http://localhost:5107/api/externa/v1/solicitudes-cirugia" -Method Post `
    -Headers @{ Authorization = "Bearer $token" } -ContentType "application/json; charset=utf-8" -Body ([Text.Encoding]::UTF8.GetBytes($cuerpo))
Write-Host "Solicitud enviada a Quirófano (folio de Urgencias $folio):" -ForegroundColor Green
$respuesta.data.attributes | Format-List
