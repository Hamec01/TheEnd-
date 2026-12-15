# Finds a control of the editor by process id through UI Automation; never touches the mouse, keyboard or other windows.
# Usage: ui-control.ps1 -EditorPid <id> -Name <part of the text> -Do invoke|enabled|exists, or -Do set|select -Value <text> for a field or a list
param([Parameter(Mandatory)][int]$EditorPid, [Parameter(Mandatory)][string]$Name, [ValidateSet('invoke', 'enabled', 'exists', 'set', 'get', 'select', 'add', 'focus', 'toggle', 'choose')][string]$Do = 'invoke', [string]$Value)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$auto = [Windows.Automation.AutomationElement]
$tree = [Windows.Automation.TreeScope]
$byPid = New-Object Windows.Automation.PropertyCondition($auto::ProcessIdProperty, $EditorPid)
$allWindows = $auto::RootElement.FindAll($tree::Children, $byPid)
$window = $null
$maxArea = -1.0
foreach ($w in $allWindows) {
    $rect = $w.Current.BoundingRectangle
    $area = [double]$rect.Width * [double]$rect.Height
    if ($area -gt $maxArea) {
        $maxArea = $area
        $window = $w
    }
}
if (-not $window) { Write-Output 'no-window'; exit 2 }
function Find-Control($type) {
    $byType = New-Object Windows.Automation.PropertyCondition($auto::ControlTypeProperty, $type)
    # All names come with the search in one request: asking the editor for each name separately took most of the time.
    $names = New-Object Windows.Automation.CacheRequest; $names.Add($auto::NameProperty)
    $scope = $names.Activate()
    try { $items = $window.FindAll($tree::Descendants, $byType) } finally { $scope.Dispose() }
    foreach ($item in $items) { if ($item.Cached.Name -like "*$Name*") { return $item } }
    return $null
}
$kind = switch ($Do) { 'set' { [Windows.Automation.ControlType]::Edit } 'get' { [Windows.Automation.ControlType]::Edit } 'focus' { [Windows.Automation.ControlType]::Edit } 'select' { $null } 'add' { $null } 'choose' { [Windows.Automation.ControlType]::RadioButton } default { [Windows.Automation.ControlType]::Button } }
function Find-Target {
    if ($Do -notin 'select', 'add') {
        $found = Find-Control $kind
        # A choice such as a terrain material is a radio button, not a push button.
        if (-not $found -and $Do -in 'exists', 'enabled', 'toggle') { $found = Find-Control ([Windows.Automation.ControlType]::RadioButton) }
        return $found
    }
    $found = Find-Control ([Windows.Automation.ControlType]::ComboBox)
    if ($found) { return $found }
    return Find-Control ([Windows.Automation.ControlType]::List)
}
$button = Find-Target
if (-not $button) {
    # The button may sit on a hidden tab of a dock group, not loaded until shown: bring tabs forward until it appears.
    $byTab = New-Object Windows.Automation.PropertyCondition($auto::ControlTypeProperty, [Windows.Automation.ControlType]::TabItem)
    $tabs = @($window.FindAll($tree::Descendants, $byTab))
    # A long run (ui-control-server.ps1) remembers which tab had the control and tries that one first.
    $known = if ($global:UiControlTabs) { $global:UiControlTabs["$Do|$Name"] }
    if ($known) { $tabs = @($tabs | Where-Object { $_.Current.Name -eq $known }) + @($tabs | Where-Object { $_.Current.Name -ne $known }) }
    foreach ($tab in $tabs) {
        $tab.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
        for ($try = 0; $try -lt 3 -and -not $button; $try++) { Start-Sleep -Milliseconds 100; $button = Find-Target }
        if ($button) { if ($global:UiControlTabs) { $global:UiControlTabs["$Do|$Name"] = $tab.Current.Name }; break }
    }
}
if (-not $button) { Write-Output 'not-found'; exit 3 }
if ($Do -eq 'toggle') { $button.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle(); Write-Output 'ok'; exit 0 }
if ($Do -eq 'choose') { $button.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select(); Write-Output 'ok'; exit 0 }
if ($Do -eq 'focus') { $button.SetFocus(); Write-Output 'ok'; exit 0 }
if ($Do -eq 'enabled') { Write-Output $button.Current.IsEnabled.ToString().ToLowerInvariant(); exit 0 }
if ($Do -eq 'exists') { Write-Output 'true'; exit 0 }
if ($Do -eq 'get') { [Console]::OutputEncoding = [Text.Encoding]::UTF8; Write-Output $button.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value; exit 0 }
if ($Do -eq 'set') { $button.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($Value); Write-Output 'ok'; exit 0 }
if ($Do -in 'select', 'add') {
    $expand = $null
    if ($button.TryGetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern, [ref]$expand)) { $expand.Expand(); Start-Sleep -Milliseconds 300 }
    $byItem = New-Object Windows.Automation.PropertyCondition($auto::ControlTypeProperty, [Windows.Automation.ControlType]::ListItem)
    # A list that has just opened fills in over several frames, longer on a busy machine.
    for ($try = 0; $try -lt 20; $try++) {
        # A list closes itself when the editor loses focus to another program: open it again.
        if ($expand -and $expand.Current.ExpandCollapseState -eq 'Collapsed') { $expand.Expand(); Start-Sleep -Milliseconds 150 }
        foreach ($item in $button.FindAll($tree::Descendants, $byItem)) {
            if ($item.Current.Name -like "*$Value*") {
                $pick = $item.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern)
                if ($Do -eq 'add') { $pick.AddToSelection() } else { $pick.Select() }
                if ($expand) { $expand.Collapse() }
                Write-Output 'ok'; exit 0
            }
        }
        Start-Sleep -Milliseconds 150
    }
    if ($expand) { $expand.Collapse() }
    Write-Output 'no-item'; exit 5
}
if (-not $button.Current.IsEnabled) { Write-Output 'disabled'; exit 4 }
$button.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
Write-Output 'ok'
