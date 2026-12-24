# Uses the desktop app on Windows the way a person would: keeps one group, adds a project folder and cleans.
# Usage: try-app.ps1 <app> <folder with made-up caches> <folder for screenshots>
param([string] $Path, [string] $Caches, [string] $Shots)
$ErrorActionPreference = 'Stop'
$Caches = (Resolve-Path $Caches).Path
Add-Type -AssemblyName System.Drawing, UIAutomationClient, UIAutomationTypes
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class Native
{
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr window, IntPtr target, int flags);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr window, int[] rectangle);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string type, string title);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr window, int message, IntPtr a, IntPtr b);
}
'@
$automation = [Windows.Automation.AutomationElement]
New-Item -ItemType Directory -Force $Shots | Out-Null

function Wait-Until([string] $What, [scriptblock] $Condition) {
    $time = [Diagnostics.Stopwatch]::StartNew()
    while ($time.Elapsed.TotalSeconds -lt 30) {
        if ($app.HasExited) { throw "The app ended with code $($app.ExitCode) while waiting for: $What" }
        $result = & $Condition
        if ($result) { Write-Host "ok: $What"; return $result }
        Start-Sleep -Milliseconds 100
    }
    Save-Screenshot failed
    throw "Not seen within 30 seconds: $What"
}
function Find([string] $Id) {
    $window = $automation::FromHandle($app.MainWindowHandle)
    $window.FindFirst('Descendants', [Windows.Automation.PropertyCondition]::new($automation::AutomationIdProperty, $Id))
}
function Find-Named([string] $Name) {
    $window = $automation::FromHandle($app.MainWindowHandle)
    $window.FindFirst('Descendants', [Windows.Automation.AndCondition]::new(
        [Windows.Automation.PropertyCondition]::new($automation::NameProperty, $Name),
        [Windows.Automation.PropertyCondition]::new($automation::ControlTypeProperty, [Windows.Automation.ControlType]::Button)))
}
function Press($Element) { $Element.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() }
function Get-Toggle([string] $Id) { (Find $Id).GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern) }
function Save-Screenshot([string] $Name) {
    $r = [int[]]::new(4)
    [void] [Native]::GetWindowRect($app.MainWindowHandle, $r)
    $image = [Drawing.Bitmap]::new($r[2] - $r[0], $r[3] - $r[1])
    $graphics = [Drawing.Graphics]::FromImage($image)
    $target = $graphics.GetHdc()
    [void] [Native]::PrintWindow($app.MainWindowHandle, $target, 2)
    $graphics.ReleaseHdc($target)
    $image.Save((Join-Path $Shots "$Name.png"))
}
function Get-VersionCount { @(Get-ChildItem "$Caches/home/.nuget/packages/*/*" -Directory).Count }
function Get-NpmCount { @(Get-ChildItem "$Caches/npm/_cacache/content-v2" -File -Recurse).Count }
function Wait-ForPreview { Wait-Until 'preview' { $clean = Find Clean; $clean -and $clean.Current.IsEnabled -and $clean.Current.Name -match '\d' } | Out-Null }
function Show-Memory { $app.Refresh(); Write-Host "Memory: $([int] ($app.WorkingSet64 / 1MB)) MB" }

$versions = Get-VersionCount
$npm = Get-NpmCount
$time = [Diagnostics.Stopwatch]::StartNew()
$app = Start-Process $Path -ArgumentList '--root', $Caches -PassThru
try {
    Wait-Until 'window' { $app.Refresh(); $app.MainWindowHandle -ne 0 } | Out-Null
    Write-Host "Window after $($time.ElapsedMilliseconds) ms"
    Wait-ForPreview
    Show-Memory
    foreach ($group in 'OldVersions', 'NuGetDownloads', 'NpmDownloads') {
        if ((Get-Toggle $group).Current.ToggleState -ne 'On') { throw "$group isn't selected at first" }
    }
    Save-Screenshot 1-start

    Press (Find ChooseFolders)
    Press (Wait-Until 'suggested folder' { Find-Named Add })
    Wait-Until 'folder was added' { Find SearchProjects } | Out-Null
    # Separately, because it only returns once the dialog is closed
    $addFolder = (Find AddFolder).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern)
    $job = Start-ThreadJob { ($using:addFolder).Invoke() }
    # The window class of all system dialogs
    Wait-Until 'folder dialog' { [Native]::FindWindow('#32770', [NullString]::Value) -ne 0 } | Out-Null
    Wait-Until 'folder dialog closed' {
        # Until the app has its answer: the first time, Windows closes this window and opens another one
        [void] [Native]::PostMessage([Native]::FindWindow('#32770', [NullString]::Value), 0x10, 0, 0)
        $job.State -in 'Completed', 'Failed'
    } | Out-Null
    Receive-Job $job -Wait
    Save-Screenshot 2-projects

    (Find NavCleanup).GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Wait-Until 'packages no project needs' { Find NotNeeded } | Out-Null
    Wait-ForPreview
    $before = (Find Clean).Current.Name
    (Get-Toggle NpmDownloads).Toggle()
    Wait-Until 'less to clean without npm' { (Find Clean).Current.Name -ne $before } | Out-Null
    Save-Screenshot 3-without-npm

    Press (Find Clean)
    $delete = Wait-Until 'confirmation' { Find-Named Delete }
    if ((Get-VersionCount) -ne $versions) { throw 'Packages were deleted before the confirmation' }
    Save-Screenshot 4-confirm
    Press $delete
    Wait-Until 'result' { Find Notice } | Out-Null
    Wait-Until 'cleanup is done' { $refresh = Find Refresh; $refresh -and $refresh.Current.IsEnabled } | Out-Null
    Save-Screenshot 5-cleaned
    Show-Memory

    Write-Host "NuGet versions: $versions before, $(Get-VersionCount) after. npm files: $npm before, $(Get-NpmCount) after."
    if ((Get-VersionCount) -ge $versions) { throw 'No packages were deleted' }
    if ((Get-NpmCount) -ne $npm) { throw 'npm files were deleted, although that group was deselected' }
}
finally {
    if (-not $app.HasExited) { $app.Kill() }
}
