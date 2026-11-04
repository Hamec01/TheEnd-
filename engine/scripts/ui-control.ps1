# Finds a control of the editor by process id through UI Automation; never touches the mouse, keyboard or other windows.
# Usage: ui-control.ps1 -EditorPid <id> -Name <part of the text> -Do invoke|enabled
param([Parameter(Mandatory)][int]$EditorPid, [Parameter(Mandatory)][string]$Name, [ValidateSet('invoke', 'enabled')][string]$Do = 'invoke')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$auto = [Windows.Automation.AutomationElement]
$tree = [Windows.Automation.TreeScope]
$byPid = New-Object Windows.Automation.PropertyCondition($auto::ProcessIdProperty, $EditorPid)
$window = $auto::RootElement.FindFirst($tree::Children, $byPid)
if (-not $window) { Write-Output 'no-window'; exit 2 }
function Find-Control($type) {
    $byType = New-Object Windows.Automation.PropertyCondition($auto::ControlTypeProperty, $type)
    foreach ($item in $window.FindAll($tree::Descendants, $byType)) { if ($item.Current.Name -like "*$Name*") { return $item } }
    return $null
}
$button = Find-Control ([Windows.Automation.ControlType]::Button)
if (-not $button) {
    # The button may sit on a hidden tab of a dock group, not loaded until shown: bring tabs forward until it appears.
    $byTab = New-Object Windows.Automation.PropertyCondition($auto::ControlTypeProperty, [Windows.Automation.ControlType]::TabItem)
    foreach ($tab in $window.FindAll($tree::Descendants, $byTab)) {
        $tab.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
        Start-Sleep -Milliseconds 300
        $button = Find-Control ([Windows.Automation.ControlType]::Button)
        if ($button) { break }
    }
}
if (-not $button) { Write-Output 'not-found'; exit 3 }
if ($Do -eq 'enabled') { Write-Output $button.Current.IsEnabled.ToString().ToLowerInvariant(); exit 0 }
if (-not $button.Current.IsEnabled) { Write-Output 'disabled'; exit 4 }
$button.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
Write-Output 'ok'
