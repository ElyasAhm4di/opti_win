# Drives the real OptiWin window through its main journeys, the way assistive tools do
# (Windows UI Automation). Runs in the build pipeline against the demo PC, so nothing real changes.
#
#   powershell -File tests\ui-smoke.ps1 -Exe app\bin\Release\OptiWin.exe -Out out

param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$Out
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms

New-Item -ItemType Directory -Force $Out | Out-Null
$report = New-Object System.Collections.Generic.List[string]
$A = [System.Windows.Automation.AutomationElement]
$T = [System.Windows.Automation.ControlType]

function Say([string]$text) { $script:report.Add($text); Write-Host $text }

function Find-Element([string]$Name, $Type = $null, [int]$TimeoutSeconds = 15, [switch]$Like) {
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    do {
        if ($Like) {
            $all = $script:root.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
            foreach ($e in $all) {
                try {
                    if ($e.Current.Name -match $Name -and (-not $Type -or $e.Current.ControlType -eq $Type)) { return $e }
                } catch { }
            }
        }
        else {
            $condition = New-Object System.Windows.Automation.PropertyCondition($A::NameProperty, $Name)
            if ($Type) {
                $byType = New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty, $Type)
                $condition = New-Object System.Windows.Automation.AndCondition($condition, $byType)
            }
            $found = $script:root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
            if ($found) { return $found }
        }
        Start-Sleep -Milliseconds 150
    } while ((Get-Date) -lt $deadline)
    throw "Could not find '$Name' on screen."
}

function Wait-Gone([string]$Name, [int]$TimeoutSeconds = 15) {
    $condition = New-Object System.Windows.Automation.PropertyCondition($A::NameProperty, $Name)
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        if (-not $script:root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)) { return }
        Start-Sleep -Milliseconds 150
    }
    throw "'$Name' is still on screen."
}

function Invoke-Element($element) { $element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() }
function Select-Element($element) { $element.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select() }
function Switch-Element($element) { $element.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle() }
function Get-Toggle($element) { [string]$element.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState }

function Step([string]$name, [scriptblock]$body) {
    try { & $body; Say "ok    $name" }
    catch {
        $script:failed++
        Say "FAIL  $name`n      $($_.Exception.Message)"
        Save-Screen "failure-$($script:failed)"
    }
}

function Save-Screen([string]$name) {
    try {
        $rect = $script:root.Current.BoundingRectangle
        if ($rect.Width -lt 50) { return }
        $bitmap = New-Object System.Drawing.Bitmap ([int]$rect.Width), ([int]$rect.Height)
        $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
        $graphics.CopyFromScreen([int]$rect.X, [int]$rect.Y, 0, 0, $bitmap.Size)
        $bitmap.Save((Join-Path $Out "$name.png"), [System.Drawing.Imaging.ImageFormat]::Png)
        $graphics.Dispose(); $bitmap.Dispose()
    }
    catch { Say "note  could not capture the screen: $($_.Exception.Message)" }
}

$failed = 0
$started = Get-Date
$process = Start-Process -FilePath $Exe -ArgumentList '--demo' -PassThru
try {
    $deadline = (Get-Date).AddSeconds(40)
    while ($process.MainWindowHandle -eq [IntPtr]::Zero -and (Get-Date) -lt $deadline -and -not $process.HasExited) {
        Start-Sleep -Milliseconds 50
        $process.Refresh()
    }
    if ($process.HasExited) { throw "OptiWin exited at startup with code $($process.ExitCode)." }
    if ($process.MainWindowHandle -eq [IntPtr]::Zero) { throw 'The window did not appear within 40 seconds.' }
    $startup = [int]((Get-Date) - $started).TotalMilliseconds
    $root = $A::FromHandle($process.MainWindowHandle)
    Say "Window title: $($root.Current.Name)"
    Say "Window shown after $startup ms"
    Say ''

    Step 'home shows what there is to improve, startup apps included' {
        $title = Find-Element '^\d+ improvements ready$' -Like
        $script:ready = [int]($title.Current.Name -replace '\D', '')
        # The demo PC: the recommended settings not yet in place, and six apps that can start later.
        if ($script:ready -lt 18) { throw "Only $($script:ready) improvements are offered." }
        Find-Element 'Open Installed apps' $T::Button | Out-Null   # two antivirus programs are pointed out
        Find-Element 'Use the Mac look' $T::Button | Out-Null
        Save-Screen 'window-1-home'
    }

    Step 'review lists the changes, and applying them updates the home page' {
        Invoke-Element (Find-Element 'Review and apply' $T::Button)
        Find-Element "Apply $ready changes" | Out-Null
        Find-Element 'Discord' $T::CheckBox | Out-Null   # startup apps are listed with the settings
        Invoke-Element (Find-Element "Apply ($ready)" $T::Button)
        Find-Element 'Everything is in order' -TimeoutSeconds 30 | Out-Null
        Find-Element "$ready changes applied" | Out-Null
        Save-Screen 'window-2-all-on'
    }

    Step 'the notification undoes the whole batch' {
        Invoke-Element (Find-Element 'Undo' $T::Button)
        Find-Element "$ready improvements ready" -TimeoutSeconds 30 | Out-Null
        Find-Element "$ready changes undone" | Out-Null   # the work itself is finished, not just announced
    }

    Step 'a section opens from the rail' {
        Select-Element (Find-Element 'File Explorer' $T::RadioButton)
        Find-Element 'Show real file extensions' $T::CheckBox | Out-Null
    }

    Step 'flipping a switch without a click still applies the setting' {
        $switch = Find-Element 'Show real file extensions' $T::CheckBox
        if ((Get-Toggle $switch) -ne 'Off') { throw "The switch starts as $(Get-Toggle $switch)." }
        Switch-Element $switch
        Find-Element 'Recommended settings are on' | Out-Null
        Start-Sleep -Milliseconds 800
        if ((Get-Toggle $switch) -ne 'On') { throw 'The switch did not stay on.' }
        Find-Element 'Restart File Explorer' $T::Button | Out-Null
        Save-Screen 'window-3-section'
    }

    Step 'a setting that was already in place cannot be switched off by mistake' {
        $locked = Find-Element 'Show hidden files' $T::CheckBox
        if ($locked.Current.IsEnabled) { throw 'The switch should be locked.' }
    }

    Step 'History lists the change and undoes it' {
        Select-Element (Find-Element 'History' $T::RadioButton)
        Invoke-Element (Find-Element 'Undo: Show real file extensions' $T::Button)
        Find-Element 'OptiWin has not changed anything yet' | Out-Null
    }

    Step 'an administrator setting goes through and can be undone' {
        $name = 'Search without web results (asks for administrator permission)'
        Select-Element (Find-Element 'Search' $T::RadioButton)
        Switch-Element (Find-Element $name $T::CheckBox)
        # History only lists a change once it has really been made.
        Select-Element (Find-Element 'History' $T::RadioButton)
        Find-Element 'Undo: Search without web results' $T::Button | Out-Null
        Select-Element (Find-Element 'Search' $T::RadioButton)
        $switch = Find-Element $name $T::CheckBox
        if ((Get-Toggle $switch) -ne 'On') { throw 'The switch is not on after the change.' }
        Switch-Element $switch
        Select-Element (Find-Element 'History' $T::RadioButton)
        Find-Element 'OptiWin has not changed anything yet' | Out-Null
        Select-Element (Find-Element 'Search' $T::RadioButton)
    }

    Step 'installing a tool shows progress and ends as installed' {
        Invoke-Element (Find-Element 'Install: Everything: find any file instantly' $T::Button -TimeoutSeconds 20)
        Find-Element 'Installation finished.' -TimeoutSeconds 30 | Out-Null
    }

    Step 'uninstalling an app asks first' {
        Select-Element (Find-Element 'Apps' $T::RadioButton)
        Invoke-Element (Find-Element 'Uninstall: Clipchamp' $T::Button -TimeoutSeconds 20)
        Find-Element 'Uninstall Clipchamp?' | Out-Null
        Invoke-Element (Find-Element 'Cancel' $T::Button)
        Wait-Gone 'Uninstall Clipchamp?'
        Find-Element 'Uninstall: Clipchamp' $T::Button | Out-Null
    }

    Step 'search finds settings and says so when there are none' {
        $box = Find-Element 'Search settings' $T::Edit
        $box.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('ads')
        Find-Element '^\d+ settings? found$' -Like | Out-Null
        Save-Screen 'window-4-search'
        $box.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('zzzz')
        Find-Element 'No settings found' | Out-Null
        $box.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('')
        Find-Element 'Uninstall: Clipchamp' $T::Button | Out-Null
    }

    Step 'a startup app is stopped and allowed again with its switch' {
        Select-Element (Find-Element 'Startup apps' $T::RadioButton)
        $switch = Find-Element 'Discord, starts with Windows' $T::CheckBox
        if ((Get-Toggle $switch) -ne 'On') { throw "Discord should start with Windows; its switch is $(Get-Toggle $switch)." }
        Switch-Element $switch
        Start-Sleep -Milliseconds 900
        if ((Get-Toggle $switch) -ne 'Off') { throw 'The switch did not stay off.' }
        Find-Element '^Stop \d+ apps? starting with Windows$' $T::Button -Like | Out-Null
        Save-Screen 'window-5-startup'
        Switch-Element $switch
        Start-Sleep -Milliseconds 900
        if ((Get-Toggle $switch) -ne 'On') { throw 'Discord was not allowed to start again.' }
    }

    Step 'the terminal is made Linux-like, and the bar says how to see it' {
        Select-Element (Find-Element 'Developer' $T::RadioButton)
        $switch = Find-Element 'A Linux and Mac-style terminal' $T::CheckBox
        Switch-Element $switch
        Find-Element 'Close Windows Terminal and open it again to see its new look.' | Out-Null
        if ((Get-Toggle $switch) -ne 'On') { throw 'The switch is not on.' }
    }

    Step 'a whole look is applied after its review, then everything is undone' {
        Select-Element (Find-Element 'Look & feel' $T::RadioButton)
        Invoke-Element (Find-Element 'Use the Mac look' $T::Button)
        Find-Element 'Apply the Mac look' | Out-Null
        Invoke-Element (Find-Element '^Apply \(\d+\)$' $T::Button -Like)
        Find-Element '^The Mac look is on\. The taskbar now hides' $null -TimeoutSeconds 30 -Like | Out-Null
        Find-Element 'In use' | Out-Null
        Save-Screen 'window-6-mac-look'
        Select-Element (Find-Element 'History' $T::RadioButton)
        Invoke-Element (Find-Element 'Undo all' $T::Button)
        Invoke-Element (Find-Element '^Undo \d+ changes$' $T::Button -Like)   # the dialog's own button
        Find-Element 'OptiWin has not changed anything yet' -TimeoutSeconds 30 | Out-Null
    }

    $process.Refresh()
    Say ''
    Say ("Memory in use: {0:N0} MB working set, {1:N0} MB private" -f ($process.WorkingSet64 / 1MB), ($process.PrivateMemorySize64 / 1MB))
}
catch {
    Say "FAIL  $($_.Exception.Message)"
    $failed++
}
finally {
    if (-not $process.HasExited) {
        $null = $process.CloseMainWindow()
        if (-not $process.WaitForExit(5000)) { $process.Kill() }
    }
}

$log = Join-Path $env:LOCALAPPDATA 'OptiWin\optiwin.log'
if (Test-Path $log) { Say ''; Say 'Application log:'; Get-Content $log | ForEach-Object { Say $_ } }

Say ''
Say "$failed failed."
$report | Set-Content -Path (Join-Path $Out 'ui-smoke.txt') -Encoding UTF8
if ($failed -gt 0) { exit 1 }
