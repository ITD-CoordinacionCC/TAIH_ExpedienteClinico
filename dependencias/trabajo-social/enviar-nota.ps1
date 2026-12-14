# Manda a Expediente una nota de Trabajo Social (CU-39, EXP-6 NOTA_TRABAJO_SOCIAL) con el token de servicio de Trabajo
# Social (aplicación prueba-ts de la Seguridad local) y la forma del contrato. Es lo que el código de Trabajo Social
# mandaría: su cliente ExpedienteClient.EnviarNotaSocial existe pero hoy ningún flujo suyo lo llama, y su forma tiene
# dos diferencias con el contrato (contenido como texto y fechaDocumento con hora), que nuestra API rechaza con 400.
#
#   powershell -ExecutionPolicy Bypass -File dependencias/trabajo-social/enviar-nota.ps1
param([string]$PacienteUuid = "a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d")

$ErrorActionPreference = "Stop"
$datos = [IO.File]::ReadAllText((Join-Path $env:LOCALAPPDATA "TAIH_Expediente\seguridad-local\datos.json")) | ConvertFrom-Json
$secreto = $datos.aplicaciones."prueba-ts"
if (-not $secreto) { throw "La Seguridad local no tiene la aplicación prueba-ts. Ejecute scripts/seguridad-local.ps1" }

$token = (Invoke-RestMethod "http://localhost:5089/connect/token" -Method Post -ContentType "application/x-www-form-urlencoded" `
    -Body @{ grant_type = "client_credentials"; client_id = "prueba-ts"; client_secret = $secreto }).access_token

$folio = "TS-NS-" + (Get-Date -Format "yyyyMMdd") + "-" + (Get-Random -Minimum 100000 -Maximum 999999)
$cuerpo = @{ data = @{ type = "documentoAdjunto"; attributes = @{
    moduloOrigen = "TS"; folioReferencia = $folio; pacienteUuid = $PacienteUuid; tipoDocumento = "NOTA_TRABAJO_SOCIAL"
    # Marta López Díaz, trabajadora de su base de prueba (personal de Trabajo Social).
    autorPersonalUuid = "0b48d630-9fe6-4a21-ab58-38e7b9c47d7f"; fechaDocumento = (Get-Date -Format "yyyy-MM-dd")
    titulo = "Estudio socioeconómico"; folioOrden = $null; referenciaImagenes = $null; archivo = $null
    contenido = @{ motivo = "Valoración social al ingreso"; redDeApoyo = "Esposo e hija; viven en Durango"
                   situacionEconomica = "Ingreso familiar estable"; plan = "Seguimiento al egreso" } } } } | ConvertTo-Json -Depth 6

$respuesta = Invoke-RestMethod "http://localhost:5104/api/documentos-adjuntos" -Method Post `
    -Headers @{ Authorization = "Bearer $token" } -ContentType "application/json; charset=utf-8" -Body ([Text.Encoding]::UTF8.GetBytes($cuerpo))
Write-Host "Nota de Trabajo Social recibida por Expediente (folio de TS $folio):" -ForegroundColor Green
$respuesta.data.attributes | Format-List
