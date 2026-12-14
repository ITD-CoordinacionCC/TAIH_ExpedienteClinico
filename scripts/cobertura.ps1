# Corre las pruebas unitarias y de integración (una tras otra) y genera el reporte de cobertura combinado.
# Uso (desde la raíz del repositorio):   powershell -ExecutionPolicy Bypass -File scripts/cobertura.ps1
# Requiere: dotnet tool install --global dotnet-reportgenerator-globaltool
$ErrorActionPreference = 'Stop'
$raiz = Split-Path -Parent $PSScriptRoot
$salida = Join-Path $raiz 'cobertura'

if (Test-Path $salida) { Remove-Item -Recurse -Force $salida }

foreach ($proyecto in 'TAIH_ExpedienteClinico.UnitTests', 'TAIH_ExpedienteClinico.IntegrationTests', 'TAIH_ExpedienteClinico.WebTests') {
    dotnet test (Join-Path $raiz "tests/$proyecto") --settings (Join-Path $raiz 'coverage.runsettings') --results-directory $salida
    if ($LASTEXITCODE -ne 0) { throw "Fallaron las pruebas de $proyecto." }
}

reportgenerator "-reports:$salida/**/coverage.cobertura.xml" "-targetdir:$salida/reporte" '-reporttypes:Html;TextSummary'
Get-Content (Join-Path $salida 'reporte/Summary.txt') | Select-Object -First 20
Write-Host "Reporte HTML: $salida/reporte/index.html"
