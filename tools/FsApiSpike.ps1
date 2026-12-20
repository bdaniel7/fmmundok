<#
.SYNOPSIS
  M0 FSAPI spike for Roberts Stream 93i (Frontier Silicon NetRemote).
.DESCRIPTION
  Probes FSAPI endpoints, creates a session, reads key nodes, lists modes,
  and reports results. Non-destructive except optional seek test (explicit).
.PARAMETER RadioHost
  Radio IP address or hostname (e.g. 192.168.1.50).
.PARAMETER Pin
  Radio PIN (default 1234).
.PARAMETER Port
  HTTP port (default 80).
.PARAMETER OutFile
  Optional path to save the report.
.PARAMETER TestSeekTo
  Optional seek target in the same units as netRemote.play.position. Only use
  while a seekable USB/DLNA track is playing.
.EXAMPLE
  .\tools\FsApiSpike.ps1 -RadioHost 192.168.1.50 -Pin 1234 -OutFile .\docs\m0-report.txt
#>
[CmdletBinding()]
param(
  [Parameter(Mandatory = $true)][string]$RadioHost,
  [string]$Pin = "1234",
  [int]$Port = 80,
  [string]$OutFile,
  [Nullable[int]]$TestSeekTo = $null
)

$ErrorActionPreference = 'Stop'
$script:Lines = New-Object System.Collections.Generic.List[string]
$script:Results = New-Object System.Collections.Generic.List[object]

function Write-Report([string]$Text = "") {
  $script:Lines.Add($Text)
  Write-Host $Text
}

function Get-StatusText([xml]$Xml) {
  $n = $Xml.SelectSingleNode('/fsapiResponse/status')
  if ($null -ne $n) { return $n.InnerText.Trim() }
  return '<no-status>'
}

function Get-ValueText([xml]$Xml) {
  $n = $Xml.SelectSingleNode('/fsapiResponse/value')
  if ($null -eq $n) { return $null }
  # value may contain <u32>, <s32>, <u8>, <c8_array>, <u8_array> etc.
  $child = $n.SelectSingleNode('*')
  if ($null -ne $child) { return $child.InnerText }
  return $n.InnerText
}

function Invoke-FsApiRaw([string]$Url) {
  try {
    $resp = Invoke-WebRequest -Uri $Url -UseBasicParsing -TimeoutSec 8
    $xml = [xml]$resp.Content
    return [pscustomobject]@{
      Ok      = $true
      Url     = $Url
      Status  = Get-StatusText $xml
      Value   = Get-ValueText $xml
      Raw     = $resp.Content.Trim()
      Error   = $null
    }
  }
  catch {
    return [pscustomobject]@{
      Ok      = $false
      Url     = $Url
      Status  = '<request-failed>'
      Value   = $null
      Raw     = $null
      Error   = $_.Exception.Message
    }
  }
}

function Add-Result([string]$Name, [string]$Node, $Result) {
  $script:Results.Add([pscustomobject]@{
    Name   = $Name
    Node   = $Node
    Ok     = $Result.Ok
    Status = $Result.Status
    Value  = $Result.Value
    Error  = $Result.Error
  }) | Out-Null
  $status = if ($Result.Ok) { $Result.Status } else { 'ERROR' }
  $value = if ($null -ne $Result.Error) { $Result.Error } elseif ($null -ne $Result.Value) { $Result.Value } else { '' }
  Write-Report ("[{0}] {1}" -f $status, $Name)
  Write-Report ("  node:  {0}" -f $Node)
  Write-Report ("  value: {0}" -f $value)
  if ($Result.Ok -and $Result.Raw) {
    $rawOneLine = ($Result.Raw -replace "\s+", ' ').Trim()
    if ($rawOneLine.Length -gt 300) { $rawOneLine = $rawOneLine.Substring(0, 300) + '...' }
    Write-Report ("  xml:   {0}" -f $rawOneLine)
  }
  Write-Report ""
}

function Invoke-Get([string]$Name, [string]$Node, [string]$Base, [string]$Pin, [string]$Sid) {
  $url = "{0}/GET/{1}?pin={2}&sid={3}" -f $Base, $Node, [uri]::EscapeDataString($Pin), [uri]::EscapeDataString($Sid)
  $r = Invoke-FsApiRaw $url
  Add-Result $Name $Node $r
  return $r
}

function Invoke-List([string]$Name, [string]$Node, [string]$Base, [string]$Pin, [string]$Sid, [int]$Max = 20) {
  $url = "{0}/LIST_GET_NEXT/{1}/-1?pin={2}&sid={3}&maxItems={4}" -f $Base, $Node, [uri]::EscapeDataString($Pin), [uri]::EscapeDataString($Sid), $Max
  $r = Invoke-FsApiRaw $url
  Add-Result $Name "LIST_GET_NEXT/$Node/-1?maxItems=$Max" $r
  return $r
}

$Base = "http://$RadioHost`:$Port/fsapi"
Write-Report "=== Roberts 93i / Frontier Silicon FSAPI Spike ==="
Write-Report "Date:    $(Get-Date -Format o)"
Write-Report "Radio:   $RadioHost`:$Port"
Write-Report "Base:    $Base"
Write-Report "Pin:     $Pin"
Write-Report ""

# 1. Create session
Write-Report "## Session"
$createUrl = "{0}/CREATE_SESSION?pin={1}" -f $Base, [uri]::EscapeDataString($Pin)
$session = Invoke-FsApiRaw $createUrl
Add-Result "CREATE_SESSION" "CREATE_SESSION?pin=***" $session

if (-not $session.Ok -or $session.Status -ne 'FS_OK' -or [string]::IsNullOrWhiteSpace($session.Value)) {
  Write-Report "FATAL: Could not create session. Check IP, port, PIN, and that the radio is on the same network."
  if ($OutFile) { $script:Lines | Set-Content -Path $OutFile -Encoding UTF8; Write-Host "Report saved to $OutFile" }
  exit 1
}
$Sid = $session.Value.Trim()
Write-Report "Session ID: $Sid"
Write-Report ""

# 2. Device / mode info
Write-Report "## Device / Mode"
Invoke-Get "Friendly name" "netRemote.sys.info.friendlyName" $Base $Pin $Sid | Out-Null
Invoke-Get "Power" "netRemote.sys.power" $Base $Pin $Sid | Out-Null
Invoke-Get "Current mode" "netRemote.sys.mode" $Base $Pin $Sid | Out-Null
Invoke-Get "Mode (readable key)" "netRemote.sys.mode.readable" $Base $Pin $Sid | Out-Null
Invoke-Get "Valid modes (caps)" "netRemote.sys.caps.validModes" $Base $Pin $Sid | Out-Null
Invoke-List "Valid modes list" "netRemote.sys.caps.validModes" $Base $Pin $Sid 50 | Out-Null
Invoke-Get "Volume" "netRemote.sys.audio.volume" $Base $Pin $Sid | Out-Null
Invoke-Get "Mute" "netRemote.sys.audio.mute" $Base $Pin $Sid | Out-Null
Write-Report ""

# 3. Now playing / seek
Write-Report "## Now Playing / Seek (read while a track/station is active)"
Invoke-Get "Play status" "netRemote.play.status" $Base $Pin $Sid | Out-Null
Invoke-Get "Play control caps/info" "netRemote.play.caps" $Base $Pin $Sid | Out-Null
Invoke-Get "Name" "netRemote.play.info.name" $Base $Pin $Sid | Out-Null
Invoke-Get "Text" "netRemote.play.info.text" $Base $Pin $Sid | Out-Null
Invoke-Get "Artist" "netRemote.play.info.artist" $Base $Pin $Sid | Out-Null
Invoke-Get "Album" "netRemote.play.info.album" $Base $Pin $Sid | Out-Null
Invoke-Get "Graphic URI" "netRemote.play.info.graphicUri" $Base $Pin $Sid | Out-Null
$dur = Invoke-Get "Duration" "netRemote.play.info.duration" $Base $Pin $Sid
$pos = Invoke-Get "Position" "netRemote.play.position" $Base $Pin $Sid
Invoke-Get "Shuffle" "netRemote.play.shuffle" $Base $Pin $Sid | Out-Null
Invoke-Get "Repeat" "netRemote.play.repeat" $Base $Pin $Sid | Out-Null
Write-Report ""

Write-Report "## Seek unit check (manual interpretation)"
Write-Report "  duration raw: $($dur.Value)"
Write-Report "  position raw: $($pos.Value)"
Write-Report "  Compare these to the radio display: if a 3:30 track shows duration 210 -> seconds; if 210000 -> milliseconds."
Write-Report ""

# 4. Navigation (read-only)
Write-Report "## Navigation (read-only; run in USB, DLNA and Internet Radio modes separately)"
Invoke-Get "Nav state" "netRemote.nav.state" $Base $Pin $Sid | Out-Null
Invoke-Get "Nav status" "netRemote.nav.status" $Base $Pin $Sid | Out-Null
Invoke-Get "Nav numItems" "netRemote.nav.numItems" $Base $Pin $Sid | Out-Null
Invoke-Get "Nav caps" "netRemote.nav.caps" $Base $Pin $Sid | Out-Null
Invoke-Get "Nav errorStr" "netRemote.nav.errorStr" $Base $Pin $Sid | Out-Null
Invoke-List "Nav list (first 10)" "netRemote.nav.list" $Base $Pin $Sid 10 | Out-Null
Write-Report ""

# 5. Optional seek test
if ($null -ne $TestSeekTo) {
  Write-Report "## Optional seek test"
  Write-Report "  Setting netRemote.play.position to $TestSeekTo (ensure a SEEKABLE track is playing)."
  $url = "{0}/SET/netRemote.play.position?pin={1}&sid={2}&value={3}" -f $Base, [uri]::EscapeDataString($Pin), [uri]::EscapeDataString($Sid), $TestSeekTo
  $r = Invoke-FsApiRaw $url
  Add-Result "SET position=$TestSeekTo" "netRemote.play.position=$TestSeekTo" $r
  Start-Sleep -Milliseconds 800
  Invoke-Get "Position after seek" "netRemote.play.position" $Base $Pin $Sid | Out-Null
  Write-Report ""
}

# 6. Summary
Write-Report "## Summary"
$ok = @($script:Results | Where-Object { $_.Status -eq 'FS_OK' }).Count
$fail = @($script:Results | Where-Object { $_.Status -ne 'FS_OK' }).Count
Write-Report "  FS_OK: $ok"
Write-Report "  Non-OK/failed: $fail"
Write-Report ""
Write-Report "## Next actions (manual, on the real radio)"
Write-Report "  - Re-run this script while the radio is in each mode: Internet Radio, USB, DLNA/Media Player."
Write-Report "  - For each mode, record netRemote.sys.mode value and the nav list output."
Write-Report "  - During USB/DLNA playback, confirm duration/position units and run with -TestSeekTo."
Write-Report "  - Record any FS_NODE_DOES_NOT_EXIST / FS_NODE_BLOCKED responses in the node map."
Write-Report "  - Update src/RobertsRadio.Core/FsApi/FsApiNodes.cs with confirmed values."

if ($OutFile) {
  $dir = Split-Path -Parent $OutFile
  if ($dir -and -not (Test-Path $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
  $script:Lines | Set-Content -Path $OutFile -Encoding UTF8
  Write-Report ""
  Write-Report "Report saved to: $OutFile"
}
