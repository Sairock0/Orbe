# Ayudante de desarrollo:  .\orbe.ps1 pruebas  |  .\orbe.ps1 paquetes
param([Parameter(Mandatory)][ValidateSet('pruebas', 'paquetes')][string]$Tarea)
$ErrorActionPreference = 'Stop'
$raiz = $PSScriptRoot
$propias = Join-Path $env:USERPROFILE '.orbe-herramientas'

# Usa las herramientas de .orbe-herramientas si existen; si no, las instaladas en el sistema.
if (Test-Path $propias) {
    $env:DOTNET_ROOT = "$propias\dotnet"
    $env:JAVA_HOME = (Get-ChildItem "$propias\jdk" -Directory | Select-Object -First 1).FullName
    $env:ANDROID_HOME = "$propias\sdk"
    $env:Path = "$propias\dotnet;$env:Path"
}
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$firma = Join-Path $env:USERPROFILE '.orbe-firma\firma.properties'
if (-not $env:ORBE_FIRMA -and (Test-Path $firma)) { $env:ORBE_FIRMA = $firma }

function Invoke-Paso([string]$Nombre, [scriptblock]$Orden) {
    Write-Host "== $Nombre" -ForegroundColor Cyan
    & $Orden
    if ($LASTEXITCODE -ne 0) { throw "Fallo: $Nombre" }
}

Push-Location "$raiz\movil"
try {
    if ($Tarea -eq 'pruebas') {
        Invoke-Paso 'Pruebas del PC' { dotnet test "$raiz\pc\Orbe.Tests" --nologo }
        Invoke-Paso 'Pruebas de Android' { .\gradlew.bat :app:testDebugUnitTest --console=plain -q --no-daemon "-Pkotlin.compiler.execution.strategy=in-process" }
        Write-Host 'Todo correcto.' -ForegroundColor Green
    }
    else {
        if (-not $env:ORBE_FIRMA) { throw 'Falta la clave de firma: define ORBE_FIRMA con la ruta de firma.properties.' }
        # Cada parte lleva su número: si solo cambia el PC, el teléfono no tiene que reinstalar nada.
        $version = ([xml](Get-Content "$raiz\pc\Orbe\Orbe.csproj")).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
        $versionMovil = [regex]::Match((Get-Content "$raiz\movil\app\build.gradle.kts" -Raw), 'versionName = "([^"]+)"').Groups[1].Value
        $salida = New-Item -ItemType Directory -Force "$raiz\salida"
        Invoke-Paso 'Programa de Windows' { dotnet publish "$raiz\pc\Orbe" -c Release -o "$raiz\pc\Orbe\bin\publicar" --nologo }
        Invoke-Paso 'App de Android' { .\gradlew.bat :app:assembleRelease --console=plain -q --no-daemon "-Pkotlin.compiler.execution.strategy=in-process" }
        Copy-Item "$raiz\pc\Orbe\bin\publicar\Orbe.exe" "$salida\Orbe-Windows-$version.exe" -Force
        Copy-Item "$raiz\movil\app\build\outputs\apk\release\app-release.apk" "$salida\Orbe-Android-$versionMovil.apk" -Force
        Get-ChildItem $salida | Select-Object Name, @{ n = 'MB'; e = { [math]::Round($_.Length / 1MB, 1) } }
    }
}
finally { Pop-Location }
