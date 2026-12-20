<#
.SYNOPSIS
  Builds the Android app for both:
    - the supported net10.0-android target using the current SDK (9+)
    - the legacy net8.0-android target using SDK 8 from build/net8/global.json
  Both targets keep SupportedOSPlatformVersion=23 (Android 6.0+).
#>
[CmdletBinding()]
param(
    [string]$Configuration = "Debug",
    [switch]$SupportedOnly,
    [switch]$Net8Only
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repoRoot 'src\RobertsRadio.Android\RobertsRadio.Android.csproj'

function Build([string]$label, [string]$workingDirectory, [string[]]$arguments) {
    Write-Host ""
    Write-Host "=== $label ==="
    Push-Location $workingDirectory
    try {
        & dotnet @arguments
        if ($LASTEXITCODE -ne 0) {
            throw "$label failed with exit code $LASTEXITCODE"
        }
    }
    finally {
        Pop-Location
    }
}

if (-not $Net8Only) {
    Build "Supported .NET for Android (net10.0-android)" $repoRoot @(
        'build', $project,
        '-c', $Configuration,
        '-f', 'net10.0-android',
        '-v', 'minimal'
    )
}

if (-not $SupportedOnly) {
    Build "Legacy .NET for Android (net8.0-android, EOL warning suppressed)" (Join-Path $PSScriptRoot 'net8') @(
        'build', $project,
        '-c', $Configuration,
        '-v', 'minimal'
    )
}

Write-Host ""
Write-Host "Android builds completed."
