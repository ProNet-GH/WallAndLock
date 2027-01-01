<#
.SYNOPSIS
    Sets one random picture from the chosen folders (or the fixed picture) as the Windows lock screen.
    A picture that was online-only in OneDrive goes back to online-only afterwards, so nothing stays on disk.

.NOTES
    - Must run in Windows PowerShell 5.1 (powershell.exe). PowerShell 7 (pwsh) has no WinRT bridge.
    - WallAndLock.exe writes this script to the user folder and runs it without a window.
    - Only a tiny state folder is kept: %LOCALAPPDATA%\WallAndLock (history + last-run log, a few KB).
#>
param(
    [string]$Config = (Join-Path $env:ProgramFiles 'WallAndLock\settings.json'),
    [int]$NoRepeatCount = 20,         # don't reuse any of the last N images
    [switch]$Reapply,                 # put back the last picture (used by the guard)
    [string]$Picture                  # show this one instead (the black picture at night)
)

$ErrorActionPreference = 'Stop'

$stateDir  = Join-Path $env:LOCALAPPDATA 'WallAndLock'
$histFile  = Join-Path $stateDir 'history.txt'
$logFile   = Join-Path $stateDir 'last-run.log'
New-Item -ItemType Directory -Force -Path $stateDir | Out-Null
$log = New-Object System.Collections.Generic.List[string]
function Log([string]$m) { $log.Add("$(Get-Date -Format s)  $m") }

# Raw Win32 attribute bits used by OneDrive Files On-Demand
$ATTR_OFFLINE             = 0x00001000
$ATTR_PINNED              = 0x00080000   # "Always keep on this device"
$ATTR_RECALL_ON_DATA_ACC  = 0x00400000   # online-only placeholder

# ---- WinRT helpers (await IAsyncOperation / IAsyncAction from PowerShell 5.1) ----
Add-Type -AssemblyName System.Runtime.WindowsRuntime
$null = [Windows.Storage.StorageFile, Windows.Storage, ContentType = WindowsRuntime]
$null = [Windows.System.UserProfile.LockScreen, Windows.System.UserProfile, ContentType = WindowsRuntime]

$asTaskOp = [System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
    $_.Name -eq 'AsTask' -and $_.IsGenericMethod -and $_.GetParameters().Count -eq 1 -and
    $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' } | Select-Object -First 1
$asTaskAction = [System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
    $_.Name -eq 'AsTask' -and -not $_.IsGenericMethod -and $_.GetParameters().Count -eq 1 -and
    $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncAction' } | Select-Object -First 1

function Await($op, [Type]$resultType) {
    $t = $asTaskOp.MakeGenericMethod($resultType).Invoke($null, @($op))
    $null = $t.Wait(-1); $t.Result
}
function AwaitAction($op) {
    $t = $asTaskAction.Invoke($null, @($op)); $null = $t.Wait(-1)
}
function New-FitImage([string]$src, [string]$dst) {
    # Puts the whole photo on a screen-shaped black background, so the lock screen never cuts it.
    Add-Type -AssemblyName System.Drawing, System.Windows.Forms
    $b  = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $sr = [double]$b.Width / $b.Height
    $img = [System.Drawing.Image]::FromFile($src)
    try {
        if ($img.PropertyIdList -contains 0x0112) {
            switch ([BitConverter]::ToUInt16($img.GetPropertyItem(0x0112).Value, 0)) {
                2 { $img.RotateFlip('RotateNoneFlipX') }  3 { $img.RotateFlip('Rotate180FlipNone') }
                4 { $img.RotateFlip('Rotate180FlipX') }   5 { $img.RotateFlip('Rotate90FlipX') }
                6 { $img.RotateFlip('Rotate90FlipNone') } 7 { $img.RotateFlip('Rotate270FlipX') }
                8 { $img.RotateFlip('Rotate270FlipNone') }
            }
        }
        $w = $img.Width; $h = $img.Height
        if (([double]$w / $h) -gt $sr) { $cw = $w; $ch = [int][math]::Round($w / $sr) }
        else                           { $ch = $h; $cw = [int][math]::Round($h * $sr) }
        $bmp = New-Object System.Drawing.Bitmap $cw, $ch
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.Clear([System.Drawing.Color]::Black)
        $g.InterpolationMode = 'HighQualityBicubic'
        $g.DrawImage($img, [int](($cw - $w) / 2), [int](($ch - $h) / 2), $w, $h)
        $g.Dispose()
        $enc = [System.Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object { $_.MimeType -eq 'image/jpeg' }
        $ep = New-Object System.Drawing.Imaging.EncoderParameters 1
        $ep.Param[0] = New-Object System.Drawing.Imaging.EncoderParameter ([System.Drawing.Imaging.Encoder]::Quality), 92L
        $bmp.Save($dst, $enc, $ep)
        $bmp.Dispose()
    } finally { $img.Dispose() }
}
function Set-LockScreenFromPath([string]$path) {
    $sf = Await ([Windows.Storage.StorageFile]::GetFileFromPathAsync($path)) ([Windows.Storage.StorageFile])
    AwaitAction ([Windows.System.UserProfile.LockScreen]::SetImageFileAsync($sf))
}

# .heic/.heif/.webp/.avif: used when Windows can open them (an add-on such as WIC for HEIC); a JPG copy is made.
$convertExts = '.heic', '.heif', '.webp', '.avif'
function Test-WicCanOpen([string]$ext) {
    $inst = 'HKLM:\SOFTWARE\Classes\CLSID\{7ED96837-96F0-4812-B211-F13C24117ED3}\Instance'
    foreach ($k in @(Get-ChildItem $inst -ErrorAction SilentlyContinue)) {
        $e = (Get-ItemProperty "HKLM:\SOFTWARE\Classes\CLSID\$($k.PSChildName)" -ErrorAction SilentlyContinue).FileExtensions
        if ($e -and (@($e -split ',' | ForEach-Object { $_.Trim() }) -contains $ext)) { return $true }
    }
    return $false
}
function Open-Wic([string]$p) {
    Add-Type -AssemblyName PresentationCore, WindowsBase
    $fs = [IO.File]::OpenRead($p)
    try {
        $d = [Windows.Media.Imaging.BitmapDecoder]::Create($fs, [Windows.Media.Imaging.BitmapCreateOptions]::IgnoreColorProfile,
                                                          [Windows.Media.Imaging.BitmapCacheOption]::OnLoad)
        $d.Frames[0]
    } finally { $fs.Dispose() }
}
function Convert-ToJpeg([string]$src, [string]$dest) {
    $enc = New-Object Windows.Media.Imaging.JpegBitmapEncoder
    $enc.QualityLevel = 92
    $enc.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create((Open-Wic $src)))
    $fs = [IO.File]::Create($dest); try { $enc.Save($fs) } finally { $fs.Dispose() }
}

# Online sources: WallAndLock downloads their pictures into a folder of its own (the same name as in Online.cs).
$onlineRoot = Join-Path $stateDir 'online'
function Get-OnlineDir([string]$source) {
    [uint64]$h = 2166136261
    foreach ($c in $source.ToCharArray()) { $h = (($h -bxor [uint64][int]$c) * [uint64]16777619) % [uint64]4294967296 }
    $kind = ($source -split ':')[1].ToLowerInvariant()
    if (@('nasa', 'commons', 'met') -notcontains $kind) { $kind = 'link' }
    Join-Path $onlineRoot ('{0}_{1:x8}' -f $kind, $h)
}
# Pictures chosen as "Never show this again".
$hidden = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
$hiddenFile = Join-Path $stateDir 'hidden.txt'
if (Test-Path -LiteralPath $hiddenFile) { foreach ($l in @(Get-Content -LiteralPath $hiddenFile -Encoding UTF8)) { if ($l) { $null = $hidden.Add($l) } } }

$pick = $null; $wasOnlineOnly = $false; $tmp = $null; $conv = $null
try {
    if (-not (Test-Path -LiteralPath $Config)) { throw "Config not found: $Config" }
    # settings.json (written by WallAndLock; may also be edited by hand)
    $cfg = Get-Content -LiteralPath $Config -Raw -Encoding UTF8 | ConvertFrom-Json
    $mode = "$($cfg.mode)"
    if ($cfg.lockOn -eq $false) { $mode = 'default' }   # its On tick is off: Windows' own picture
    $fixedMode = $mode -eq 'fixed'
    $fixedPath = "$($cfg.fixedPicture)"
    $windowsPath = @(Get-ChildItem "$env:SystemRoot\Web\Screen" -File -ErrorAction SilentlyContinue |
                     Sort-Object Name | Select-Object -ExpandProperty FullName)[0]
    if ($mode -eq 'default' -or $mode -eq 'video') {
        # No fixed picture and no folders (or videos on the main screen, shown by WallAndLock): the Windows default lock screen picture.
        $fixedPath = $windowsPath
        $fixedMode = $true
    }
    $lastLockFile = Join-Path $stateDir 'lastlock.txt'
    $skipHistory = $false
    if ($Picture) { $fixedPath = $Picture; $fixedMode = $true }
    elseif ($Reapply -and -not $fixedMode -and (Test-Path $lastLockFile)) {
        $fixedPath = @(Get-Content -LiteralPath $lastLockFile -Encoding UTF8)[0]; $fixedMode = $true
    }
    if ($fixedMode) {
        if (-not $fixedPath -or -not (Test-Path -LiteralPath $fixedPath)) { throw "Fixed picture not found: $fixedPath" }
        $pick = Get-Item -LiteralPath $fixedPath -Force
        $attr = [int64]$pick.Attributes
        $wasOnlineOnly = (($attr -band ($ATTR_RECALL_ON_DATA_ACC -bor $ATTR_OFFLINE)) -ne 0) -and (($attr -band $ATTR_PINNED) -eq 0)
        $files = @($pick); $history = @(); $skipHistory = $true
        # A fixed picture in OneDrive goes back to online-only after use, unless "Always keep on this device" is chosen.
        $od = @($env:OneDrive, $env:OneDriveCommercial, $env:OneDriveConsumer) | Where-Object { $_ }
        if ((($attr -band $ATTR_PINNED) -eq 0) -and
            @($od | Where-Object { $pick.FullName.StartsWith($_.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase) }).Count -gt 0) { $wasOnlineOnly = $true }
    } else {
    # settings.json "folders": [ { "path": "C:\\...", "subfolders": true } ]
    $entries = @()
    foreach ($f in @($cfg.folders)) {
        if ($f -and "$($f.path)".Trim()) {
            $p = "$($f.path)".Trim()
            if ($p -like 'online:*') { $p = Get-OnlineDir $p }
            $entries += [pscustomobject]@{ Recurse = [bool]$f.subfolders; Path = $p }
        }
    }
    $exts  = @('.jpg', '.jpeg', '.png', '.bmp') + @($convertExts | Where-Object { Test-WicCanOpen $_ })
    $vexts = '.mp4', '.m4v', '.mov', '.wmv', '.avi', '.mkv', '.mpg', '.mpeg', '.3gp', '.3g2', '.ts', '.mts', '.m2ts', '.vob', '.asf'
    $files = New-Object System.Collections.Generic.List[IO.FileInfo]; $videoCount = 0
    foreach ($e in $entries) {
        if (-not (Test-Path -LiteralPath $e.Path)) { Log "Folder not found, skipped: $($e.Path)"; continue }
        # Listing a OneDrive folder reads metadata only - it does NOT download anything.
        $opt = [IO.SearchOption]::TopDirectoryOnly; if ($e.Recurse) { $opt = [IO.SearchOption]::AllDirectories }
        try {
            foreach ($f in (New-Object IO.DirectoryInfo $e.Path).EnumerateFiles('*', $opt)) {
                $x = $f.Extension.ToLowerInvariant()
                if ($exts -contains $x) { if (-not $hidden.Contains($f.FullName)) { $files.Add($f) } } elseif ($vexts -contains $x) { $videoCount++ }
            }
        } catch { Log "Folder problem: $($e.Path): $($_.Exception.Message)" }
    }
    if ($files.Count -eq 0 -and $videoCount -gt 0) {
        # Only videos: WallAndLock plays them over the lock screen (with "Hide the clock"); the lock picture stays as it is.
        Remove-Item -LiteralPath (Join-Path $stateDir 'lockview.img') -Force -ErrorAction SilentlyContinue
        Log "Only videos in the chosen folders ($videoCount): the lock screen picture is left as it is."
        # After the night it is still black: the Windows default picture instead.
        if ((Test-Path $lastLockFile) -and "$(Get-Content -LiteralPath $lastLockFile -Encoding UTF8)" -like '*\wall_black.png') {
            Set-LockScreenFromPath $windowsPath
            Set-Content -Path $lastLockFile -Value $windowsPath -Encoding UTF8
        }
        return
    }
    if ($files.Count -eq 0) { throw "No images found in the chosen folders." }

    $history = @(); if (Test-Path $histFile) { $history = @(Get-Content $histFile) }
    $recent = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    foreach ($h in $history) { if ($h) { $null = $recent.Add($h) } }
    $candidates = New-Object System.Collections.Generic.List[IO.FileInfo]
    foreach ($f in $files) { if (-not $recent.Contains($f.FullName)) { $candidates.Add($f) } }
    if ($candidates.Count -eq 0) { $candidates = $files }
    # ---- aspect-ratio filter (settings: "ratio": "16:9" or "any", "tolerance": 10) ----
    $ratioWanted = 0.0; $tol = 0.10
    if ("$($cfg.ratio)" -match '^\s*(\d+)\s*:\s*(\d+)\s*$' -and [double]$matches[2] -gt 0) { $ratioWanted = [double]$matches[1] / [double]$matches[2] }
    if ("$($cfg.tolerance)" -match '^\d+$') { $tol = [double]$cfg.tolerance / 100 }
    # "Show whole picture": black bars fill the rest, so any shape fits.
    if ("$($cfg.lockfit)" -eq 'fit') { $ratioWanted = 0.0 }
    $ratioFile = Join-Path $stateDir 'ratios.txt'
    $ratioCache = @{}; $cacheDirty = $false
    if (Test-Path $ratioFile) {
        foreach ($l in (Get-Content $ratioFile -Encoding UTF8)) {
            # 0 = could not be read (older versions saved it): not remembered, so it is tried again.
            $i = $l.IndexOf('|'); if ($i -gt 0) { $v = [double]::Parse($l.Substring(0, $i), [Globalization.CultureInfo]::InvariantCulture); if ($v -gt 0) { $ratioCache[$l.Substring($i + 1)] = $v } }
        }
    }
    Add-Type -AssemblyName System.Drawing
    function Test-OnlineOnly($f) {
        $a = [int64](Get-Item -LiteralPath $f.FullName -Force).Attributes
        (($a -band ($ATTR_RECALL_ON_DATA_ACC -bor $ATTR_OFFLINE)) -ne 0) -and (($a -band $ATTR_PINNED) -eq 0)
    }
    function Get-Ratio([string]$p) {
        if ($convertExts -contains [IO.Path]::GetExtension($p).ToLowerInvariant()) {
            try { $f = Open-Wic $p; if ($f.PixelHeight -gt 0) { return [double]$f.PixelWidth / $f.PixelHeight } } catch { }
            return 0.0
        }
        try {
            $fs = [IO.File]::OpenRead($p)
            try {
                $img = [System.Drawing.Image]::FromStream($fs, $false, $false)
                try {
                    $w = $img.Width; $h = $img.Height
                    if ($img.PropertyIdList -contains 0x0112) {
                        $o = [BitConverter]::ToUInt16($img.GetPropertyItem(0x0112).Value, 0)
                        if ($o -ge 5 -and $o -le 8) { $t = $w; $w = $h; $h = $t }   # rotated photo
                    }
                    if ($h -gt 0) { [double]$w / $h } else { 0.0 }
                } finally { $img.Dispose() }
            } finally { $fs.Dispose() }
        } catch { 0.0 }
    }

    $rng = New-Object Random   # shuffle
    for ($i = $candidates.Count - 1; $i -gt 0; $i--) { $j = $rng.Next($i + 1); $t = $candidates[$i]; $candidates[$i] = $candidates[$j]; $candidates[$j] = $t }
    $script:tries = 0; $script:skip = @{}
    # The next picture in the shuffled list that has the right shape (and was not skipped).
    function Select-Next {
        foreach ($c in $candidates) {
            if ($script:skip.ContainsKey($c.FullName)) { continue }
            if ($ratioWanted -le 0) { return [pscustomobject]@{ File = $c; Off = (Test-OnlineOnly $c) } }
            if ($ratioCache.ContainsKey($c.FullName)) { $off = $false; $r = $ratioCache[$c.FullName] }
            else {
                if ($script:tries -ge 15) { continue }        # limit downloads per run
                $script:tries++
                $off = Test-OnlineOnly $c
                $r = Get-Ratio $c.FullName
                # A picture that could not be read (e.g. OneDrive closed) is not remembered, so it is tried again later.
                if ($r -gt 0) { $ratioCache[$c.FullName] = $r; $script:cacheDirty = $true }
            }
            # Online pictures get more room (photos are mostly 3:2); those from your own link are always used.
            $tolF = $tol
            if ($c.FullName.StartsWith("$onlineRoot\link_", [StringComparison]::OrdinalIgnoreCase)) { $tolF = 1000 }
            elseif ($c.FullName.StartsWith("$onlineRoot\", [StringComparison]::OrdinalIgnoreCase)) { $tolF = [math]::Max($tol, 0.4) }
            $ok = ($r -gt 0) -and ([math]::Abs($r - $ratioWanted) / $ratioWanted -le $tolF)
            if ($ok) { return [pscustomobject]@{ File = $c; Off = ($off -or (Test-OnlineOnly $c)) } }
            $script:skip[$c.FullName] = $true
            if ($off) { & "$env:SystemRoot\System32\attrib.exe" '+U' '-P' $c.FullName 2>&1 | Out-Null }   # free wrong-shaped photo
        }
        return $null
    }
    }

    # Uses the picked picture: the copy for the other screens, then the lock screen itself.
    function Use-Picture {
        # .heic and the like: a JPG copy in TEMP is used instead (deleted in finally).
        $src = $pick.FullName
        if ($convertExts -contains $pick.Extension.ToLowerInvariant()) {
            $script:conv = Join-Path $env:TEMP ("lockscreen_{0}.jpg" -f [guid]::NewGuid().ToString('N'))
            Convert-ToJpeg $pick.FullName $script:conv
            $src = $script:conv
        }
        # "Show on my other screens while locked": keep one local copy that the locked-screen viewer shows.
        # Done before setting the lock screen, so both screens change at about the same moment.
        if ($cfg.lockview -eq $true) {
            $lv = Join-Path $stateDir 'lockview.img'
            Copy-Item -LiteralPath $src -Destination "$lv.tmp" -Force
            Move-Item -LiteralPath "$lv.tmp" -Destination $lv -Force
            (Get-Item -LiteralPath $lv).LastWriteTime = Get-Date   # so the viewer sees every change
            Log "Copied for the other screens."
        }
        if ($Picture -and $cfg.lockOn -eq $false) { return }   # its On tick is off: only the other screens go black
        if ("$($cfg.lockfit)" -eq 'fit') {
            # Whole picture: build a screen-shaped copy in TEMP, set it, delete it (in finally).
            $script:tmp = Join-Path $env:TEMP ("lockscreen_{0}.jpg" -f [guid]::NewGuid().ToString('N'))
            New-FitImage $src $script:tmp
            Set-LockScreenFromPath $script:tmp
        }
        else { try {
            # Preferred path: hand the OneDrive file straight to Windows - no temp copy at all.
            # Reading it hydrates just this one file on demand.
            Set-LockScreenFromPath $src
        }
        catch {
            # Fallback: copy to %TEMP%, set, delete (temp copy lives only for a second).
            Log "Direct set failed ($($_.Exception.Message)); retrying via temp copy"
            $script:tmp = Join-Path $env:TEMP ("lockscreen_{0}{1}" -f [guid]::NewGuid().ToString('N'), [IO.Path]::GetExtension($src))
            Copy-Item -LiteralPath $src -Destination $script:tmp
            Set-LockScreenFromPath $script:tmp
        } }
    }

    # A picture OneDrive can't deliver (or that can't be opened) is skipped and another one is tried, up to 3 in all.
    $attempt = 0
    while ($true) {
        $attempt++
        if (-not $fixedMode) {
            $next = Select-Next
            if (-not $next) { throw "No usable picture with the chosen aspect ratio found (checked $($script:tries) new ones this run)." }
            $pick = $next.File; $wasOnlineOnly = $next.Off
        }
        Log "Picked: $($pick.FullName)  (online-only before: $wasOnlineOnly)"
        try { Use-Picture; break }
        catch {
            $msg = $_.Exception.Message
            if ($script:tmp -and (Test-Path -LiteralPath $script:tmp)) { Remove-Item -LiteralPath $script:tmp -Force -ErrorAction SilentlyContinue }
            $script:tmp = $null
            if ($script:conv -and (Test-Path -LiteralPath $script:conv)) { Remove-Item -LiteralPath $script:conv -Force -ErrorAction SilentlyContinue }
            $script:conv = $null
            if ($fixedMode -or $attempt -ge 3) { throw }
            Log "Could not use this picture ($msg); trying another one."
            $script:skip[$pick.FullName] = $true
            if ($wasOnlineOnly) { & "$env:SystemRoot\System32\attrib.exe" '+U' '-P' $pick.FullName 2>&1 | Out-Null }
            $pick = $null; $wasOnlineOnly = $false
        }
    }
    if ($script:cacheDirty) {
        # The desktop part may be writing the same file at this moment; then these shapes are looked up again another time.
        try {
            $ratioCache.GetEnumerator() | ForEach-Object { $_.Value.ToString([Globalization.CultureInfo]::InvariantCulture) + '|' + $_.Key } |
                Set-Content -Path $ratioFile -Encoding UTF8
        } catch { }
    }
    Log "Lock screen updated."
    Set-Content -Path $lastLockFile -Value $pick.FullName -Encoding UTF8

    if (-not $skipHistory) {
    $history = @($pick.FullName) + $history
    $keep = [Math]::Max(0, [Math]::Min($NoRepeatCount, $files.Count - 1))
    $history | Select-Object -First $keep | Set-Content -Path $histFile -Encoding UTF8
    }
}
catch {
    Log "ERROR: $($_.Exception.Message)"
}
finally {
    if ($tmp -and (Test-Path -LiteralPath $tmp)) { Remove-Item -LiteralPath $tmp -Force -ErrorAction SilentlyContinue }
    if ($conv -and (Test-Path -LiteralPath $conv)) { Remove-Item -LiteralPath $conv -Force -ErrorAction SilentlyContinue }

    # Send the file back to the cloud: Unpinned + not Pinned = online-only, local data freed.
    if ($pick -and $wasOnlineOnly) {
        & "$env:SystemRoot\System32\attrib.exe" '+U' '-P' $pick.FullName 2>&1 | Out-Null
        Log "Returned to online-only."
    }
    $log | Set-Content -Path $logFile -Encoding UTF8
}
