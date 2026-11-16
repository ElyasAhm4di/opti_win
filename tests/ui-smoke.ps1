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

    Step 'home shows what there is to improve' {
        Find-Element '13 settings to improve' | Out-Null
        Save-Screen 'window-1-home'
    }

    Step 'review lists the settings, and turning them on updates the home page' {
        Invoke-Element (Find-Element 'Review and turn on' $T::Button)
        Invoke-Element (Find-Element 'Turn on (13)' $T::Button)
        Find-Element 'Everything is in order' | Out-Null
        Find-Element '13 settings turned on' | Out-Null
        Save-Screen 'window-2-all-on'
    }

    Step 'the notification undoes the whole batch' {
        Invoke-Element (Find-Element 'Undo' $T::Button)
        Find-Element '13 settings to improve' | Out-Null
        Find-Element '13 changes undone' | Out-Null   # the work itself is finished, not just announced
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
