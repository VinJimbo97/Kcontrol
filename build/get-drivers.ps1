# Descarga los drivers que se incluyen en los paquetes (no se suben al repo, ver .gitignore):
#   lib/interception/  install-interception.exe, x64/interception.dll, LICENSE-LGPL-3.0.txt
#   lib/vigembus/      ViGEmBus_*.exe, LICENSE.txt
#
# Uso:  powershell -ExecutionPolicy Bypass -File build\get-drivers.ps1 [-Force]
# (Script solo en ASCII a proposito: Windows PowerShell 5.1 lee los .ps1 sin BOM como ANSI.)

param([switch]$Force)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'   # Invoke-WebRequest es MUY lento con la barra de progreso
$root = Split-Path -Parent $PSScriptRoot
$lib = Join-Path $root 'lib'
$headers = @{ 'User-Agent' = 'kcontrol-build' }

function Write-Step($text) { Write-Host "==> $text" -ForegroundColor Cyan }

# ---------------------------------------------------------------- Interception
$interceptionDir = Join-Path $lib 'interception'
$installer = Join-Path $interceptionDir 'install-interception.exe'
if ($Force -or -not (Test-Path $installer)) {
    Write-Step 'Descargando Interception v1.0.1'
    $tmp = Join-Path ([IO.Path]::GetTempPath()) ('kcontrol-interception-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Force $tmp | Out-Null
    try {
        $zip = Join-Path $tmp 'Interception.zip'
        Invoke-WebRequest -Uri 'https://github.com/oblitum/Interception/releases/download/v1.0.1/Interception.zip' -OutFile $zip -Headers $headers -UseBasicParsing
        Expand-Archive -Path $zip -DestinationPath $tmp -Force
        $src = Join-Path $tmp 'Interception'
        New-Item -ItemType Directory -Force (Join-Path $interceptionDir 'x64') | Out-Null
        Copy-Item (Join-Path $src 'command line installer\install-interception.exe') $installer -Force
        Copy-Item (Join-Path $src 'library\x64\interception.dll') (Join-Path $interceptionDir 'x64\interception.dll') -Force
        Copy-Item (Join-Path $src 'licenses\non-commercial-usage\LGPL 3.0.txt') (Join-Path $interceptionDir 'LICENSE-LGPL-3.0.txt') -Force
    }
    finally {
        Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue
    }
} else {
    Write-Step 'Interception ya descargado'
}

# ---------------------------------------------------------------- ViGEmBus
$vigemDir = Join-Path $lib 'vigembus'
New-Item -ItemType Directory -Force $vigemDir | Out-Null
$existing = Get-ChildItem $vigemDir -Filter 'ViGEmBus_*.exe' -ErrorAction SilentlyContinue | Select-Object -First 1
if ($Force -or -not $existing) {
    Write-Step 'Buscando la ultima version de ViGEmBus'
    $release = Invoke-RestMethod -Uri 'https://api.github.com/repos/nefarius/ViGEmBus/releases/latest' -Headers $headers
    $asset = $release.assets | Where-Object { $_.name -like 'ViGEmBus_*.exe' } | Select-Object -First 1
    Write-Step "Descargando $($asset.name)"
    Get-ChildItem $vigemDir -Filter 'ViGEmBus_*.exe' | Remove-Item -Force
    $existing = Join-Path $vigemDir $asset.name
    Invoke-WebRequest -Uri $asset.browser_download_url -OutFile $existing -Headers $headers -UseBasicParsing
    $existing = Get-Item $existing
} else {
    Write-Step "ViGEmBus ya descargado ($($existing.Name))"
}

$license = Join-Path $vigemDir 'LICENSE.txt'
if ($Force -or -not (Test-Path $license)) {
    Write-Step 'Descargando licencia de ViGEmBus'
    $ok = $false
    foreach ($branch in 'master', 'main') {
        try {
            Invoke-WebRequest -Uri "https://raw.githubusercontent.com/nefarius/ViGEmBus/$branch/LICENSE" -OutFile $license -Headers $headers -UseBasicParsing
            $ok = $true
            break
        } catch { }
    }
    if (-not $ok) { throw 'No se pudo descargar la licencia de ViGEmBus.' }
}

# ---------------------------------------------------------------- Comprobaciones
Write-Step 'Firmas digitales'
foreach ($file in @($installer, (Join-Path $interceptionDir 'x64\interception.dll'), $existing.FullName)) {
    $sig = Get-AuthenticodeSignature $file
    $who = if ($sig.SignerCertificate) { $sig.SignerCertificate.GetNameInfo('SimpleName', $false) } else { '-' }
    Write-Host ('    {0,-45} {1,-12} {2}' -f (Split-Path -Leaf $file), $sig.Status, $who)
}

# La copia de desarrollo de interception.dll (la usa el proyecto KControl.Input).
Write-Step 'Listo. Archivos en lib\'
Get-ChildItem -Recurse -File $lib | ForEach-Object { '    ' + $_.FullName.Substring($root.Length + 1) + ('  ({0:N0} bytes)' -f $_.Length) }
