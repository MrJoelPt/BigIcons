# Install-BigIcons.ps1
# Builds the BigIcons KeePass plugin from BigIcons.cs (next to this script)
# against YOUR KeePass.exe, then copies it into KeePass's Plugins folder.
# made by MrJoelPt

Add-Type -AssemblyName System.Windows.Forms
$title = "BigIcons installer - made by MrJoelPt"

function Say($msg, $icon = "Information") {
    [System.Windows.Forms.MessageBox]::Show($msg, $title, "OK", $icon) | Out-Null
}

$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$src  = Join-Path $here "BigIcons.cs"
if (-not (Test-Path $src)) { Say "BigIcons.cs not found next to this script:`n$here" "Error"; exit 1 }

# 1) Find KeePass.exe (running instance first, then usual install paths, then ask)
$kp = $null
$proc = Get-Process -Name KeePass -ErrorAction SilentlyContinue | Select-Object -First 1
if ($proc -and $proc.Path) { $kp = $proc.Path }
if (-not $kp) {
    $candidates = @(
        "$env:ProgramFiles\KeePass Password Safe 2\KeePass.exe",
        "${env:ProgramFiles(x86)}\KeePass Password Safe 2\KeePass.exe",
        "$env:LOCALAPPDATA\Programs\KeePass Password Safe 2\KeePass.exe"
    )
    foreach ($c in $candidates) { if ($c -and (Test-Path $c)) { $kp = $c; break } }
}
if (-not $kp) {
    $dlg = New-Object System.Windows.Forms.OpenFileDialog
    $dlg.Title = "Where is KeePass.exe?"
    $dlg.Filter = "KeePass.exe|KeePass.exe"
    if ($dlg.ShowDialog() -ne "OK") { exit 1 }
    $kp = $dlg.FileName
}
$kpDir = Split-Path -Parent $kp
$plugins = Join-Path $kpDir "Plugins"

# 2) Find the C# compiler that ships with Windows (.NET Framework 4.x)
$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR "Microsoft.NET\Framework\v4.0.30319\csc.exe" }
if (-not (Test-Path $csc)) { Say "Couldn't find the .NET Framework C# compiler (csc.exe)." "Error"; exit 1 }

# 3) Build
$tmpDll = Join-Path $env:TEMP "BigIcons.dll"
if (Test-Path $tmpDll) { Remove-Item $tmpDll -Force }
$out = & $csc /nologo /optimize+ /target:library "/out:$tmpDll" "/reference:$kp" `
    /reference:System.Windows.Forms.dll /reference:System.Drawing.dll "$src" 2>&1
if ($LASTEXITCODE -ne 0 -or -not (Test-Path $tmpDll)) {
    Say ("Build failed:`n`n" + ($out | Out-String)) "Error"; exit 1
}

# 4) KeePass locks the old BigIcons.dll while it runs, so it must be closed
while (Get-Process -Name KeePass -ErrorAction SilentlyContinue) {
    $r = [System.Windows.Forms.MessageBox]::Show("Please close KeePass so the plugin can be updated, then click OK.", $title, "OKCancel", "Warning")
    if ($r -ne "OK") { exit 1 }
}

# 5) Copy into KeePass\Plugins (asks for admin only if needed)
$dest = Join-Path $plugins "BigIcons.dll"
try {
    if (-not (Test-Path $plugins)) { New-Item -ItemType Directory -Path $plugins -ErrorAction Stop | Out-Null }
    Copy-Item $tmpDll $dest -Force -ErrorAction Stop
} catch {
    $cmd = "New-Item -ItemType Directory -Force -Path '$plugins' | Out-Null; Copy-Item '$tmpDll' '$dest' -Force"
    $p = Start-Process powershell -Verb RunAs -Wait -PassThru -WindowStyle Hidden `
        -ArgumentList "-NoProfile -ExecutionPolicy Bypass -Command $cmd"
    if (-not (Test-Path $dest)) { Say "Couldn't copy the plugin to:`n$plugins" "Error"; exit 1 }
}

$msg = "BigIcons 1.4 installed in:`n$plugins`n`n"
$msg += "Start KeePass again to load it.`n`n"
$msg += "Then go to Tools > Big Icons to pick the size for the entries list and the groups tree."
Say $msg
