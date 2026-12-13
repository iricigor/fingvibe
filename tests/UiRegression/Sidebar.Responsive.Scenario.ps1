Switch-SidebarPane
$compactWidth = (Find-SidebarElement AutomationId NetworkNavItem).Current.BoundingRectangle.Width / $scale
if ($compactWidth -ge 80) { throw "Closing the expanded pane must leave a compact icon rail." }
foreach ($entry in @(
    @{ Id = "NetworkActivityNavItem"; Page = "NetworkActivityPage" },
    @{ Id = "NetworkHealthToolNavItem"; Page = "NetworkHealthScroll" }
)) {
    $network = Find-SidebarElement AutomationId NetworkNavItem
    Focus-SidebarWindow
    $network.SetFocus()
    $null = Wait-UiRegressionState -Description 'compact Network keyboard focus' -Condition {
        (Find-SidebarElement AutomationId NetworkNavItem).Current.HasKeyboardFocus
    }
    [SidebarReviewKeyboard]::Tap(0x0D)
    $null = Find-SidebarElement AutomationId NetworkPage
    $null = Find-SidebarElement AutomationId NetworkActivityNavItem
    $null = Find-SidebarElement AutomationId NetworkHealthToolNavItem
    (Find-SidebarElement AutomationId $entry.Id).SetFocus()
    [SidebarReviewKeyboard]::Tap(0x0D)
    $null = Find-SidebarElement AutomationId $entry.Page
    (Find-SidebarElement Name "Back to Network").GetCurrentPattern(
        [System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    $null = Find-SidebarElement AutomationId NetworkPage
}
Select-SidebarPage Devices "Search devices"
$devicesItem = Find-SidebarElement AutomationId DevicesNavItem
$devicesExpansion = $devicesItem.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
if ($devicesExpansion.Current.ExpandCollapseState -eq 'Expanded') { $devicesExpansion.Collapse() }
$null = Wait-UiRegressionState -Description 'Devices submenu collapsed for top-level keyboard navigation' -Condition {
    $devicesExpansion.Current.ExpandCollapseState -eq 'Collapsed'
}
$devicesItem.SetFocus()
[SidebarReviewKeyboard]::Tap(0x28)
[SidebarReviewKeyboard]::Tap(0x0D)
$null = Find-SidebarElement Name "Search people and rooms"
Select-SidebarPage Devices "Search devices"
Start-Sleep -Milliseconds 350
Save-SidebarAppearance "sidebar-compact"
Switch-SidebarPane

# Exact palette comparisons require solid backgrounds; the preceding captures leave Mica enabled.
Set-SidebarAppearance BackdropPicker None
foreach ($width in @(800, 640)) {
    Set-SidebarWindowWidth $width
    Test-TitleBarLayout
    Switch-SidebarPane
    $null = Find-SidebarElement Name "LAN scanner"
    Resize-SidebarPane @(280)
    Assert-SidebarPaneWidth 280
    Resize-SidebarPane @(216)
    Save-SidebarAppearance "sidebar-overlay-$width" -AssertMatchingSolid
    Select-SidebarPage "People & rooms" "Search people and rooms"
    if ($width -eq 640) {
        # A parent with subtabs keeps the native overlay open so its children remain reachable.
        Switch-SidebarPane
        $null = Wait-UiRegressionState -Description 'minimal-mode navigation overlay closed' -Condition {
            -not (Find-SidebarElement AutomationId NavigationPaneHeading -Optional)
        }
        if (Find-SidebarElement AutomationId NavigationResizeGrip -Optional) {
            throw "A closed minimal-mode pane must not leave a resize divider over page content."
        }
    }
}
Write-Host "Sidebar navigation, expanded/compact/overlay layouts, and matching solid backgrounds in all six themes passed; material captures saved."
