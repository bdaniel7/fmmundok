# Probe the radio's FSAPI for hardware-UI setting nodes (read-only; no SET calls).
param(
    [string]$Base = 'http://10.0.0.36/fsapi',
    [string]$Pin  = '1234'
)

$ErrorActionPreference = 'Stop'

function New-Sid {
    $r = Invoke-WebRequest -Uri "$Base/CREATE_SESSION?pin=$Pin" -TimeoutSec 6 -UseBasicParsing
    ([regex]::Match($r.Content, '<sessionId>(.*?)</sessionId>')).Groups[1].Value
}

$sid = New-Sid
function Call-FsApi([string]$Path, [string]$Extra = '') {
    for ($a = 0; $a -lt 3; $a++) {
        $u = $Base + '/' + $Path + '?pin=' + $Pin + '&sid=' + $sid + $Extra
        try {
            $r = Invoke-WebRequest -Uri $u -TimeoutSec 5 -UseBasicParsing
            return ($r.Content -replace "\r?\n", ' ')
        } catch {
            if ($_.Exception.Response -and [int]$_.Exception.Response.StatusCode -eq 404) {
                $sid = New-Sid
                continue
            }
            if ($a -eq 2) { return '<err>' }
        }
    }
}

function Get-Status([string]$Xml) {
    if ($Xml -match '<status>([^<]+)</status>') { return $Matches[1] }
    return '?'
}

$suffixes = @(
    'validModes','eqPresets','eqBands','eq','eqPresetNames','eqBandNames','eqLevels','eqValues',
    'validEqPresets','validSleep','validSleepTimers','sleepTimers','sleepTimer','sleep','sleepModes',
    'validClockModes','clockModes','clockSources','validClockSources','clock','clockMode','clockSource',
    'validAlarms','alarms','alarm','alarmModes','validAlarmModes','alarmSources','validAlarmSources',
    'validLanguages','languages','language','validCountries','countries','country',
    'validTimezones','timezones','timezone','dst','validDisplayBrightness','displayBrightness',
    'brightness','backlight','dimmer','displayTimeout','displayModes','validDisplayModes',
    'volumeSteps','volumeRange','validVolume','validAudio','audio','audioOutputs','validAudioOutputs',
    'presets','validPresets','netRemote','info','caps','status','state','power',
    'wifi','wlan','wifiNetworks','wlanNetworks','networks','dhcp','ipConfig',
    'usb','dab','fm','internetRadio','spotify','dlna','auxin',
    'led','ledBrightness','buttons','buttonLock','keyLock','childLock',
    'standby','autoStandby','powerOnMode','wakeUp','sleepTimerValues',
    'font','theme','contrast','scrollSpeed','scroll','text','timeFormat','dateFormat'
)

Write-Output '=== LIST_GET_NEXT on netRemote.sys.caps.* ==='
foreach ($s in $suffixes) {
    $p = "LIST_GET_NEXT/netRemote.sys.caps.$s/-1"
    $xml = Call-FsApi $p '&maxItems=20'
    $st = Get-Status $xml
    if ($st -eq 'FS_OK') {
        $items = ([regex]::Matches($xml, '<item key="([^"]+)">') | ForEach-Object { $_.Groups[1].Value }) -join ','
        $labels = ([regex]::Matches($xml, '<field name="label"><c8_array>(.*?)</c8_array>') | ForEach-Object { $_.Groups[1].Value }) -join '|'
        Write-Output "OK  caps.$s  keys=$items  labels=$labels"
    }
}

$getNodes = @()
foreach ($s in $suffixes) {
    $getNodes += "netRemote.sys.$s"
    $getNodes += "netRemote.sys.caps.$s"
}
$getNodes += @(
    'netRemote.sys.power','netRemote.sys.state','netRemote.sys.mode','netRemote.sys.mode.readable',
    'netRemote.sys.sleep','netRemote.sys.clock.mode','netRemote.sys.clock.source','netRemote.sys.clock.format',
    'netRemote.sys.clock.time','netRemote.sys.clock.hour','netRemote.sys.clock.minute','netRemote.sys.clock.alarm',
    'netRemote.sys.audio.volume','netRemote.sys.audio.mute','netRemote.sys.audio.eqPreset',
    'netRemote.sys.info.friendlyName','netRemote.sys.info.radioId','netRemote.sys.info.version',
    'netRemote.sys.net.wlan.connectedSSID','netRemote.sys.net.wlan.macAddress',
    'netRemote.sys.net.ipConfig.address','netRemote.sys.net.ipConfig.gateway','netRemote.sys.net.ipConfig.netmask',
    'netRemote.sys.net.ipConfig.dhcp','netRemote.sys.net.dhcp',
    'netRemote.sys.display.brightness','netRemote.sys.display.timeout','netRemote.sys.display.contrast',
    'netRemote.sys.alarm.enabled','netRemote.sys.alarm.time','netRemote.sys.alarm.mode',
    'netRemote.sys.alarm.1.enabled','netRemote.sys.alarm.1.time','netRemote.sys.alarm.2.enabled','netRemote.sys.alarm.2.time',
    'netRemote.sys.audio.eqBands','netRemote.sys.audio.eqBand','netRemote.sys.audio.bass','netRemote.sys.audio.treble',
    'netRemote.play.shuffle','netRemote.play.repeat','netRemote.play.rate','netRemote.play.caps',
    'netRemote.play.control','netRemote.play.status','netRemote.play.position','netRemote.play.frequency',
    'netRemote.play.addPreset','netRemote.play.scrobble','netRemote.play.errorStr','netRemote.play.signalStrength'
)

Write-Output '=== GET on netRemote.sys.* / netRemote.play.* ==='
$seen = @{}
foreach ($n in ($getNodes | Sort-Object -Unique)) {
    $xml = Call-FsApi "GET/$n"
    $st = Get-Status $xml
    if ($st -eq 'FS_OK' -and $xml -match '<value>(.*?)</value>') {
        Write-Output "OK  $n => $($Matches[1])"
    } elseif ($st -ne 'FS_NODE_DOES_NOT_EXIST' -and $st -ne '?') {
        Write-Output "$st  $n"
    }
    $seen[$n] = $true
}

Write-Output '=== LIST_GET_NEXT on other prefixes ==='
foreach ($prefix in @('netRemote.sys','netRemote.play','netRemote.nav','netRemote')) {
    foreach ($s in @('eqPresets','eqBands','presets','list','alarms','sleep','clockModes','caps','info','validModes','status','state')) {
        $xml = Call-FsApi "LIST_GET_NEXT/$prefix.$s/-1" '&maxItems=20'
        if ((Get-Status $xml) -eq 'FS_OK') {
            Write-Output "OK  LIST $prefix.$s  => $xml"
        }
    }
}
