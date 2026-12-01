$null = Find-SidebarElement Name FingVibe
$null = Find-SidebarElement Name "LAN scanner"
foreach ($page in @(
    @("Network", "Public IP address"),
    @("Devices", "Search devices"),
    @("People & rooms", "Search people and rooms"),
    @("Tools", "Speed test"),
    @("Settings", "Window backdrop"),
    @("Overview", "Online devices")
)) {
    Select-SidebarPage $page[0] $page[1]
    Assert-SharedNetworkHeader
    Test-SidebarContentInset $page[0]
}
$network = Find-SidebarElement AutomationId NetworkNavItem
$menuBounds = $network.Current.BoundingRectangle
if ([Math]::Abs($menuBounds.Width / $scale - 200) -gt 4) {
    throw "Expanded navigation rows must fit the 216px pane; got $($menuBounds.Width / $scale)px."
}
$settings = Find-SidebarElement Name Settings
$peopleRooms = Find-SidebarElement AutomationId PeopleRoomsNavItem
$tools = Find-SidebarElement AutomationId ToolsNavItem
$windowBounds = Get-UiReviewWindowBounds $windowHandle
if ($settings.Current.BoundingRectangle.Top -lt $windowBounds.Top + $windowBounds.Height / 2) {
    throw "Settings must remain pinned in the bottom of the sidebar."
}
# #755: Tools joins the main destinations directly after People & rooms; its subtabs show only while it is open.
$toolsBounds = $tools.Current.BoundingRectangle
if ([Math]::Abs($toolsBounds.Top - $peopleRooms.Current.BoundingRectangle.Bottom) -gt 8 * $scale -or
    $toolsBounds.Bottom -gt $settings.Current.BoundingRectangle.Top - 40 * $scale) {
    throw "Tools must follow People & rooms in the main navigation group, with Settings alone at the bottom."
}
if ((Find-SidebarElement AutomationId SpeedTestToolNavItem -Optional) -or
    $tools.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Current.ExpandCollapseState -ne
        [System.Windows.Automation.ExpandCollapseState]::Collapsed) {
    throw "Tools subtabs must stay hidden while another page is open."
}
Test-SidebarToolSubtabs
Select-SidebarPage Overview "Online devices"
Save-SidebarAppearance "sidebar-expanded" -AssertMatchingSolid
Assert-SidebarFamilyIcons "sidebar-expanded"
Test-SidebarResizing
