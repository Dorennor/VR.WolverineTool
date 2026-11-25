# Razer Wolverine V3 Pro - backup of on-board slots and cloud profiles.
# Reads ONLY files of the Razer app (logs + app data). Never touches the controller.
#
# Usage:  powershell -ExecutionPolicy Bypass -File "$HOME\RazerBackup\razer-backup.ps1"

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8

$pkgDir    = Join-Path $env:LOCALAPPDATA 'Packages\37003RazerUSALtd.RazerWolverineforXbox_fm2vaa0rg472m'
$stateDir  = Join-Path $pkgDir 'LocalState'
$root      = Split-Path -Parent $MyInvocation.MyCommand.Path
$logArchive = Join-Path $root 'log-archive'
$stamp     = Get-Date -Format 'yyyy-MM-dd_HH-mm-ss'
$outDir    = Join-Path $root "backups\$stamp"

New-Item -ItemType Directory -Force $logArchive, $outDir | Out-Null

# 1) Archive the current app log (the app trims uilog.txt, so we keep our own copies).
$currentLog = Join-Path $stateDir 'uilog.txt'
if (Test-Path $currentLog) {
    Copy-Item $currentLog (Join-Path $logArchive "uilog_$stamp.txt")
}

# 2) Raw copy of app data (LocalState + Settings) as-is.
$rawDir = Join-Path $outDir 'raw-appdata'
New-Item -ItemType Directory -Force $rawDir | Out-Null
foreach ($sub in 'LocalState', 'Settings') {
    $src = Join-Path $pkgDir $sub
    if (Test-Path $src) {
        Get-ChildItem $src -Recurse -File | Where-Object { $_.FullName -notmatch '\\Images\\' } | ForEach-Object {
            $rel = $_.FullName.Substring($pkgDir.Length + 1)
            $dst = Join-Path $rawDir $rel
            New-Item -ItemType Directory -Force (Split-Path $dst) | Out-Null
            try { Copy-Item $_.FullName $dst -ErrorAction Stop } catch { Write-Warning "Locked (app running?): $rel" }
        }
    }
}

# 3) Parse every archived log (oldest first) for slot reads and cloud profile lists.
$slotReads = @()      # every firmware read of a fixed slot
$lastCloud = $null
$logs = Get-ChildItem $logArchive -Filter 'uilog_*.txt' | Sort-Object Name
foreach ($log in $logs) {
    foreach ($line in [IO.File]::ReadLines($log.FullName)) {
        if ($line -match '^(\S+?)Z?: \[Profile\] Updating fixed profile (\{.*\})\s*$') {
            try {
                $o = $Matches[2] | ConvertFrom-Json
                $slotReads += [pscustomobject]@{ time = $Matches[1]; id = $o.id; name = $o.name; payload = $o.payload }
            } catch {}
        }
        elseif ($line -match '^(\S+?)Z?: \[Profile\] All Profiles: (\[.*\])\s*$') {
            try { $lastCloud = [pscustomobject]@{ time = $Matches[1]; profiles = ($Matches[2] | ConvertFrom-Json) } } catch {}
        }
    }
}

# A read is "broken" when the controller returned garbage: empty mapping values
# (the app reads unset keys as "NONE", so "" means the read failed).
function Test-GoodRead($r) {
    if (-not $r.payload -or -not $r.payload.keymapping) { return $false }
    foreach ($p in $r.payload.keymapping.PSObject.Properties) { if ($p.Value -eq '') { return $false } }
    return $true
}
function Test-DefaultName($r) { return $r.name -match '^Profile [1-4]$' }

$slots   = [ordered]@{}
$history = [ordered]@{}
foreach ($id in 'slot1', 'slot2', 'slot3', 'slot4') {
    $reads = @($slotReads | Where-Object { $_.id -eq $id })
    $good  = @($reads | Where-Object { Test-GoodRead $_ })

    # distinct versions (dedupe consecutive identical reads)
    $versions = @(); $prev = $null
    foreach ($r in $good) {
        $key = ($r.name + '|' + ($r.payload | ConvertTo-Json -Depth 20 -Compress))
        if ($key -ne $prev) { $versions += $r; $prev = $key }
    }
    $history[$id] = $versions

    $latest = $good | Select-Object -Last 1
    if ($latest) {
        $name = $latest.name
        $note = $null
        if (Test-DefaultName $latest) {
            # The app's bug writes "Profile N" over real names - recover the last real one.
            $real = $good | Where-Object { -not (Test-DefaultName $_) } | Select-Object -Last 1
            if ($real) { $note = "name on controller was '$name' (app bug); last real name '$($real.name)' from $($real.time)"; $name = $real.name }
        }
        $slots[$id] = [ordered]@{ name = $name; readAt = $latest.time; note = $note; payload = $latest.payload }
    }
}

# 4) Write results.
$slots   | ConvertTo-Json -Depth 30 | Set-Content (Join-Path $outDir 'onboard-slots.json') -Encoding UTF8
$history | ConvertTo-Json -Depth 30 | Set-Content (Join-Path $outDir 'onboard-slots-history.json') -Encoding UTF8
if ($lastCloud) {
    # Build the JSON by hand: PowerShell 5 wraps nested arrays as {"value":[...],"Count":n}
    $profilesJson = ConvertTo-Json -InputObject @($lastCloud.profiles) -Depth 30
    "{`n  ""time"": ""$($lastCloud.time)"",`n  ""profiles"": $profilesJson`n}" | Set-Content (Join-Path $outDir 'cloud-profiles.json') -Encoding UTF8
}

# Human-readable summary
$sb = [Text.StringBuilder]::new()
[void]$sb.AppendLine("Razer backup $stamp")
[void]$sb.AppendLine("Logs parsed: $($logs.Count), slot reads: $($slotReads.Count)")
[void]$sb.AppendLine('')
foreach ($id in $slots.Keys) {
    $s = $slots[$id]; $p = $s.payload
    [void]$sb.AppendLine("== $id  [$($p.shortcut)]  '$($s.name)'   (read $($s.readAt))")
    if ($s.note) { [void]$sb.AppendLine("   NOTE: $($s.note)") }
    $km = ($p.keymapping.PSObject.Properties | ForEach-Object { "$($_.Name)=$($_.Value)" }) -join '  '
    [void]$sb.AppendLine("   mapping:   $km")
    [void]$sb.AppendLine("   triggers:  L $($p.triggerSettings.left.mode) $($p.triggerSettings.left.rangeFrom)-$($p.triggerSettings.left.rangeTo) act=$($p.triggerSettings.left.actuationPoint) rapid=$($p.triggerSettings.left.rapidTrigger) | R $($p.triggerSettings.right.mode) $($p.triggerSettings.right.rangeFrom)-$($p.triggerSettings.right.rangeTo) act=$($p.triggerSettings.right.actuationPoint) rapid=$($p.triggerSettings.right.rapidTrigger)")
    [void]$sb.AppendLine("   deadzone:  L $($p.deadzone.left)  R $($p.deadzone.right)  preventDouble=$($p.deadzone.preventDoubleDeadzone)   circularity=$($p.circularityMode)  ignoreDiagonals=$($p.ignoreDiagonals)")
    [void]$sb.AppendLine("   vibration: rear=$($p.vibration.rear) back=$($p.vibration.back) haptics=$($p.vibrationHaptics)   lighting: $($p.lighting.current) brightness=$($p.lighting.brightness)")
    [void]$sb.AppendLine("   versions in history: $($history[$id].Count)")
    [void]$sb.AppendLine('')
}
if ($lastCloud) {
    $custom = @($lastCloud.profiles | Where-Object { -not $_.payload.fixed })
    [void]$sb.AppendLine("== Cloud (custom) profiles: $($custom.Count)   (as of $($lastCloud.time))")
    foreach ($c in $custom) {
        $km = ($c.payload.keymapping.PSObject.Properties | ForEach-Object { "$($_.Name)=$($_.Value)" }) -join ' '
        [void]$sb.AppendLine(("   {0,-20} {1}" -f $c.profile_name, $km))
    }
}
$sb.ToString() | Set-Content (Join-Path $outDir 'summary.txt') -Encoding UTF8

Write-Host $sb.ToString()
Write-Host "Saved to: $outDir"
