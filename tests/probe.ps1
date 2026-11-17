# Collects facts from a real Windows machine for development (winget ids, Windows Terminal
# behaviour, startup entry formats...). Read-only on the machine, apart from a temporary
# Windows Terminal fragment it removes again. Output: <Out>\probe.txt
param([Parameter(Mandatory = $true)][string]$Out)

$ErrorActionPreference = 'Continue'
New-Item -ItemType Directory -Force $Out | Out-Null
$lines = New-Object System.Collections.Generic.List[string]
function Say($text) { $script:lines.Add([string]$text); Write-Host $text }

Say '== OS'
Say ([Environment]::OSVersion.VersionString)

Say ''
Say '== winget'
if (Get-Command winget -ErrorAction SilentlyContinue) {
    Say (winget --version)
    foreach ($id in 'QL-Win.QuickLook', 'Starship.Starship', 'DEVCOM.JetBrainsMonoNerdFont', 'Microsoft.PowerToys',
                     'voidtools.Everything', 'Microsoft.WindowsTerminal', 'Microsoft.PowerShell', 'Flow-Launcher.Flow-Launcher',
                     'Git.Git', 'Microsoft.WSL', 'Canonical.Ubuntu.2404') {
        $r = winget show --id $id --exact --accept-source-agreements --disable-interactivity 2>&1 | Select-Object -First 4
        Say ("{0} => exit {1} :: {2}" -f $id, $LASTEXITCODE, (($r | ForEach-Object { "$_".Trim() }) -join ' | '))
    }
}
else { Say 'winget is not installed' }

Say ''
Say '== Windows Terminal'
$wt = Get-Command wt.exe -ErrorAction SilentlyContinue
Say ("wt.exe: " + $(if ($wt) { $wt.Source } else { 'not found' }))
$packages = @(Get-AppxPackage -Name 'Microsoft.WindowsTerminal*' -ErrorAction SilentlyContinue)
foreach ($p in $packages) {
    Say ("package: " + $p.PackageFullName + "  at " + $p.InstallLocation)
    Get-ChildItem -Path $p.InstallLocation -Filter '*.ttf' -ErrorAction SilentlyContinue | ForEach-Object { Say ("  bundled font: " + $_.Name) }
}
Get-ChildItem C:\Windows\Fonts -Filter 'Cascadia*' -ErrorAction SilentlyContinue | ForEach-Object { Say ("system font: " + $_.Name) }

$fragDir = Join-Path $env:LOCALAPPDATA 'Microsoft\Windows Terminal\Fragments\OptiWinProbe'
New-Item -ItemType Directory -Force $fragDir | Out-Null
$fragment = @'
{
  "profiles": [
    { "name": "Probe Bash", "commandline": "C:\\Program Files\\Git\\bin\\bash.exe --login -i" },
    { "name": "Probe Fixed", "guid": "{8b0f7b6a-1c2d-4e5f-9a0b-123456789abc}", "commandline": "cmd.exe" }
  ],
  "schemes": [
    { "name": "Probe Scheme", "background": "#1E1E2E", "foreground": "#CDD6F4",
      "black": "#45475A", "red": "#F38BA8", "green": "#A6E3A1", "yellow": "#F9E2AF", "blue": "#89B4FA", "purple": "#F5C2E7", "cyan": "#94E2D5", "white": "#BAC2DE",
      "brightBlack": "#585B70", "brightRed": "#F38BA8", "brightGreen": "#A6E3A1", "brightYellow": "#F9E2AF", "brightBlue": "#89B4FA", "brightPurple": "#F5C2E7", "brightCyan": "#94E2D5", "brightWhite": "#A6ADC8" }
  ]
}
'@
[IO.File]::WriteAllText((Join-Path $fragDir 'probe.json'), $fragment, (New-Object System.Text.UTF8Encoding $false))

if ($wt) {
    $proc = Start-Process -FilePath $wt.Source -PassThru
    Start-Sleep -Seconds 12
    $candidates = @(
        (Join-Path $env:LOCALAPPDATA 'Microsoft\Windows Terminal\settings.json')
    )
    foreach ($p in $packages) { $candidates += (Join-Path $env:LOCALAPPDATA ("Packages\" + $p.PackageFamilyName + "\LocalState\settings.json")) }
    foreach ($path in $candidates) {
        if (Test-Path $path) {
            Say ("settings.json: " + $path)
            Get-Content $path | ForEach-Object { Say ("  | " + $_) }
        }
        else { Say ("no settings at " + $path) }
    }
    Get-Process -Name WindowsTerminal -ErrorAction SilentlyContinue | Stop-Process -Force
}
Remove-Item -Recurse -Force $fragDir -ErrorAction SilentlyContinue

Say ''
Say '== Git'
Say ("bash.exe in Program Files: " + (Test-Path 'C:\Program Files\Git\bin\bash.exe'))
$gitKey = Get-ItemProperty 'HKLM:\SOFTWARE\GitForWindows' -ErrorAction SilentlyContinue
Say ("GitForWindows InstallPath: " + $(if ($gitKey) { $gitKey.InstallPath } else { 'none' }))

Say ''
Say '== Run keys'
foreach ($k in 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run', 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run') {
    Say ("-- " + $k)
    $key = Get-Item $k -ErrorAction SilentlyContinue
    if ($key) { foreach ($n in $key.GetValueNames()) { Say ("   " + $n + " = " + $key.GetValue($n, $null, 'DoNotExpandEnvironmentNames')) } }
}
Say '== StartupApproved'
foreach ($k in 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run', 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder',
               'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run', 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32',
               'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder') {
    Say ("-- " + $k)
    $key = Get-Item $k -ErrorAction SilentlyContinue
    if ($key) { foreach ($n in $key.GetValueNames()) { $v = $key.GetValue($n); Say ("   " + $n + " = " + (($v | ForEach-Object { $_.ToString('X2') }) -join ' ')) } }
}
Say '== Startup folders'
foreach ($f in [Environment]::GetFolderPath('Startup'), [Environment]::GetFolderPath('CommonStartup')) {
    Say ("-- " + $f)
    Get-ChildItem $f -ErrorAction SilentlyContinue | ForEach-Object { Say ("   " + $_.Name) }
}

Say ''
Say '== WSL'
Say ("Lxss key: " + (Test-Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Lxss'))
$wsl = Get-Command wsl.exe -ErrorAction SilentlyContinue
Say ("wsl.exe: " + $(if ($wsl) { $wsl.Source } else { 'not found' }))

Say ''
Say '== Antivirus (SecurityCenter2)'
try {
    Get-CimInstance -Namespace root/SecurityCenter2 -ClassName AntiVirusProduct -ErrorAction Stop |
        ForEach-Object { Say ("{0} state=0x{1:X}" -f $_.displayName, $_.productState) }
}
catch { Say ("not available: " + $_.Exception.Message) }

Say ''
Say '== Wallpaper and screen'
$desk = Get-ItemProperty 'HKCU:\Control Panel\Desktop'
Say ("WallPaper=" + $desk.WallPaper + " Style=" + $desk.WallpaperStyle + " Tile=" + $desk.TileWallpaper)
Add-Type -AssemblyName System.Windows.Forms
Say ("Primary screen: " + [System.Windows.Forms.Screen]::PrimaryScreen.Bounds)

$lines | Set-Content -Path (Join-Path $Out 'probe.txt') -Encoding UTF8
