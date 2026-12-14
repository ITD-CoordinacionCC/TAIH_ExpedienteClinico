# Manda a Imagenología (levantado con scripts/modulo-local.ps1 -Modulo imagenologia) una solicitud de estudio para
# María, como lo haría Urgencias: token de servicio de la Seguridad local (aplicación prueba-urg) y POST a su API.
# En la página de Imagenología la solicitud aparece para programarla, realizarla e informarla; al enviarla a
# Expediente queda como RESULTADO_IMAGENOLOGIA de María.
#
#   powershell -ExecutionPolicy Bypass -File dependencias/imagenologia/enviar-solicitud.ps1
param([string]$PacienteUuid = "a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d")

$ErrorActionPreference = "Stop"
$datos = [IO.File]::ReadAllText((Join-Path $env:LOCALAPPDATA "TAIH_Expediente\seguridad-local\datos.json")) | ConvertFrom-Json
$secreto = $datos.aplicaciones."prueba-urg"
if (-not $secreto) { throw "La Seguridad local no tiene la aplicación prueba-urg. Ejecute scripts/seguridad-local.ps1" }

$token = (Invoke-RestMethod "http://localhost:5089/connect/token" -Method Post -ContentType "application/x-www-form-urlencoded" `
    -Body @{ grant_type = "client_credentials"; client_id = "prueba-urg"; client_secret = $secreto }).access_token

$folio = "URG-" + (Get-Date -Format "yyyyMMdd") + "-" + (Get-Random -Minimum 10000000 -Maximum 99999999)
$cuerpo = @{ data = @{ type = "solicitudEstudio"; attributes = @{
    moduloOrigen = "URG"; claveOrigen = [guid]::NewGuid().ToString(); folioReferencia = $folio
    pacienteUuid = $PacienteUuid; estudio = "RADIOGRAFIA"; prioridad = "URGENTE"
    medicoSolicitanteUuid = "b2c3d4e5-f6a7-4b8c-9d0e-1f2a3b4c5d6e"; indicaciones = "Radiografía de tórax PA" } } } | ConvertTo-Json -Depth 5

# Su base nueva no trae equipos: se da de alta un equipo de rayos X con su entrada de desarrollo (IMG_ADMIN,
# solo funciona con su API en Development). Si ya existe responde 409 y se sigue.
$equipo = @{ data = @{ type = "equipo"; attributes = @{ codigo = "RX-LAPTOP-01"; nombre = "Rayos X sala 1"; modalidad = "RX"; sala = "Sala 1"; estado = "operativo" } } } | ConvertTo-Json -Depth 4
try {
    Invoke-RestMethod "http://localhost:5027/api/equipos" -Method Post -Headers @{ Authorization = "Bearer img-dev:IMG_ADMIN" } -ContentType "application/json" -Body $equipo | Out-Null
    Write-Host "Equipo de rayos X RX-LAPTOP-01 dado de alta en Imagenología."
} catch { if ($_.Exception.Response.StatusCode.value__ -ne 409) { throw } }

# Su API está detrás de su nginx (puerto 5027), igual que en su docker-compose.
$respuesta = Invoke-RestMethod "http://localhost:5027/api/solicitudes" -Method Post `
    -Headers @{ Authorization = "Bearer $token" } -ContentType "application/json; charset=utf-8" -Body ([Text.Encoding]::UTF8.GetBytes($cuerpo))
Write-Host "Solicitud enviada a Imagenología (folio de Urgencias $folio):" -ForegroundColor Green
$respuesta.data.attributes | Format-List
