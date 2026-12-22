<#
.SYNOPSIS
  Publishes a Release Android APK and copies it to the deploy folder.

.DESCRIPTION
  Builds the deployable package for the supported .NET for Android target by default.
  Uses a JDK with jar.exe (required by Xamarin/Android packaging) when available.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\build\package-android.ps1

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\build\package-android.ps1 -Framework net8.0-android
#>
[CmdletBinding()]
param(
    [string]$Configuration = "Release",
    [string]$Framework = "net10.0-android",
    [string]$JavaSdkDirectory = "",
    [string]$OutputDir = "",
    [string]$OutputName = "RobertsRadio-0.6.0.apk"
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repoRoot 'src\RobertsRadio.Android\RobertsRadio.Android.csproj'

if ([string]::IsNullOrWhiteSpace($OutputDir)) {
    $OutputDir = Join-Path $repoRoot 'deploy'
}

if ([string]::IsNullOrWhiteSpace($JavaSdkDirectory)) {
    # Prefer a JDK that contains jar.exe; some JDK installs (e.g. jdk-25) omit it.
    $candidates = @(
        'C:\Program Files\Microsoft\jdk-21.0.13.102-hotspot',
        'C:\Program Files\Microsoft\jdk-21.0.11.10-hotspot',
        'C:\Program Files\Microsoft\jdk-11.0.16.101-hotspot'
    )
    foreach ($candidate in $candidates) {
        if (Test-Path (Join-Path $candidate 'bin\jar.exe')) {
            $JavaSdkDirectory = $candidate
            break
        }
    }
}

$publishArgs = @(
    'publish', $project,
    '-c', $Configuration,
    '-f', $Framework,
    '-v', 'minimal'
)
if (-not [string]::IsNullOrWhiteSpace($JavaSdkDirectory)) {
    $publishArgs += "-p:JavaSdkDirectory=$JavaSdkDirectory"
}

Write-Host "=== Publish Android package ==="
Write-Host "Project: $project"
Write-Host "Framework: $Framework"
Write-Host "Configuration: $Configuration"
if (-not [string]::IsNullOrWhiteSpace($JavaSdkDirectory)) {
    Write-Host "JavaSdkDirectory: $JavaSdkDirectory"
}

& dotnet @publishArgs
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE"
}

$publishDir = Join-Path $repoRoot "src\RobertsRadio.Android\bin\$Configuration\$Framework\publish"
$signedApk = Get-ChildItem -Path $publishDir -Filter '*-Signed.apk' -File -ErrorAction SilentlyContinue |
    Sort-Object LastWriteTime -Descending |
    Select-Object -First 1

if (-not $signedApk) {
    # Fall back to non-publish output (Debug builds may place APK here).
    $binDir = Join-Path $repoRoot "src\RobertsRadio.Android\bin\$Configuration\$Framework"
    $signedApk = Get-ChildItem -Path $binDir -Filter '*-Signed.apk' -File -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending |
        Select-Object -First 1
}

if (-not $signedApk) {
    throw "No *-Signed.apk found under $publishDir"
}

New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
$destination = Join-Path $OutputDir $OutputName
Copy-Item -Force $signedApk.FullName $destination

$package = Get-Item $destination
$hash = (Get-FileHash $package.FullName -Algorithm SHA256).Hash

Write-Host ""
Write-Host "Package created:"
Write-Host "  Path: $($package.FullName)"
Write-Host "  Size: $([long]$package.Length) bytes"
Write-Host "  SHA256: $hash"
Write-Host ""
Write-Host "Install:"
Write-Host "  adb install -r `"$($package.FullName)`""
