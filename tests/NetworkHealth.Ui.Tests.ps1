param(
    [Parameter(Mandatory)][string] $AppPath,
    [string] $ScreenshotDirectory,
    [ValidateRange(1024, 1280)][int] $WindowWidth = 1280
)

$ErrorActionPreference = "Stop"
$diagramDocument = [System.Xml.XmlDocument]::new()
$diagramDocument.Load((Join-Path $PSScriptRoot "..\src\FingVibe.App\Tools\NetworkHealthPage.xaml"))
$diagramCard = $diagramDocument.SelectSingleNode("//*[local-name()='Border'][.//*[@*[local-name()='Name']='DiagramScroll']]")
$statusChip = $diagramDocument.SelectSingleNode("//*[local-name()='Border'][@*[local-name()='Name']='MonitoringStatusChip']")
$resultExpanders = @($diagramDocument.SelectNodes("//*[@*[local-name()='Name']='HealthDetailsSection']/*[local-name()='Expander']"))
foreach ($name in @("RunButton", "CancelRunButton", "RunProgress", "ProgressText")) {
    if (-not $diagramCard -or -not $diagramCard.SelectSingleNode(".//*[@*[local-name()='Name']='$name']")) {
        throw "Run controls and progress must belong to the network path card they drive: $name."
    }
}
foreach ($name in @("MonitoringActivityText", "HealthStateText")) {
    if (-not $statusChip -or -not $statusChip.SelectSingleNode(".//*[@*[local-name()='Name']='$name']")) {
        throw "Background-check context and health verdict must stay in the quiet page header status: $name."
    }
}
$xamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml"
$sectionNames = @($diagramDocument.SelectNodes("//*[@*[local-name()='Name']='HealthContent']/*") |
    ForEach-Object { $_.GetAttribute("Name", $xamlNamespace) } | Where-Object { $_ })
$monitoringCard = $diagramDocument.SelectSingleNode("//*[@*[local-name()='Name']='MonitoringCard']")
$connectionCard = $diagramDocument.SelectSingleNode("//*[@*[local-name()='Name']='ConnectionChecksCard']")
$detailsSection = $diagramDocument.SelectSingleNode("//*[@*[local-name()='Name']='HealthDetailsSection']")
if (($sectionNames -join ",") -ne "NetworkPathCard,HealthDetailsSection,MonitoringCard,ConnectionChecksCard,HealthHelpSection" -or
    $statusChip.HasAttribute("Background") -or $statusChip.HasAttribute("CornerRadius") -or
    $statusChip.SelectSingleNode(".//*[local-name()='HyperlinkButton']") -or
    -not $monitoringCard.SelectSingleNode(".//*[@*[local-name()='Name']='MonitoringSwitch']") -or
    -not $monitoringCard.SelectSingleNode(".//*[@*[local-name()='Name']='MonitoringExplanation']") -or
    $connectionCard.SelectSingleNode(".//*[@*[local-name()='Name']='MonitoringSwitch']") -or
    -not $connectionCard.SelectSingleNode(".//*[@*[local-name()='Name']='AdapterPicker']") -or
    $diagramCard.GetAttribute("Name", $xamlNamespace) -ne "NetworkPathCard" -or
    ($resultExpanders | ForEach-Object { $_.GetAttribute("Name", $xamlNamespace) }) -join "," -ne "CheckpointsExpander,TracerouteExpander,IncidentsExpander" -or
    @($resultExpanders | Where-Object { $_.HasAttribute("IsExpanded") }).Count -ne 0 -or
    $diagramDocument.SelectSingleNode("//*[@*[local-name()='Name']='ServiceStatusEntryCard']") -or
    $diagramDocument.SelectSingleNode("//*[@*[local-name()='Name']='RoomMapButton']")) {
    throw "The path and collapsed results must lead, followed by monitoring, disclosed diagnostic setup and grouped help; the header status must stay undecorated and leave the toggle in monitoring."
}
$connectors = @($diagramDocument.SelectNodes("//*[local-name()='Canvas']/*[local-name()='Path']"))
if ($connectors.Count -ne 8 -or @($connectors | Where-Object { $_.GetAttribute("Data") -match '\bQ' }).Count -ne 2 -or
    $diagramDocument.SelectNodes("//*[local-name()='Polyline']").Count -ne 0) {
    throw "The provider and compact LAN-peer branches must use curved elbows, not square polyline corners."
}
foreach ($name in @("PcRouterConnector", "RouterHopConnector", "HopInternetConnector", "InternetGoogleConnector")) {
    $connector = $diagramDocument.SelectSingleNode("//*[@*[local-name()='Name']='$name']")
    if (-not $connector -or $connector.GetAttribute("Data") -notmatch '^M\d+,198 H\d+$') {
        throw "Main-path connector $name must be one straight horizontal segment on the shared device baseline."
    }
}
. (Join-Path $PSScriptRoot "..\.github\scripts\UiReviewScreenshot.ps1")
. (Join-Path $PSScriptRoot "..\.github\scripts\UiReviewAppearance.ps1")
if (-not (Get-Command Wait-UiRegressionState -ErrorAction SilentlyContinue)) {
    . (Join-Path $PSScriptRoot "UiRegression\Helpers.ps1")
}
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class NetworkHealthReviewKeyboard
{
    [DllImport("user32.dll")]
    private static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")]
    private static extern void mouse_event(uint flags, uint x, uint y, uint data, UIntPtr extra);
    public static void Wheel(int delta, bool horizontal)
    {
        mouse_event(horizontal ? 0x1000u : 0x0800u, 0, 0, unchecked((uint)delta), UIntPtr.Zero);
    }
    public static void AllowForeground()
    {
        keybd_event(0x12, 0, 0, UIntPtr.Zero);
        keybd_event(0x12, 0, 2, UIntPtr.Zero);
    }
}
"@
$previousReview = $env:FINGVIBE_UI_REVIEW
$previousPeer = $env:FINGVIBE_UI_REVIEW_PEER
$peerDirectory = Join-Path ([System.IO.Path]::GetTempPath()) "FingVibe-peer-review-$([Guid]::NewGuid().ToString('N'))"
$null = New-Item -ItemType Directory -Path $peerDirectory
$peerPath = Join-Path $peerDirectory "peer.json"
@{ Address = $null; State = 4; Latency = $null } | ConvertTo-Json | Set-Content -LiteralPath $peerPath
$env:FINGVIBE_UI_REVIEW_PEER = $peerPath
$env:FINGVIBE_UI_REVIEW = "1"
$process = $null
$peerPhase = $null
$peerPhasePassed = $false

function Find-Control([string] $Name, [System.Windows.Automation.ControlType] $Type) {
    $condition = [System.Windows.Automation.AndCondition]::new(
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty, $Name),
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty, $Type))
    $deadline = [DateTime]::UtcNow.AddSeconds(8)
    do {
        $element = $script:root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
        if ($element) { return $element }
        Start-Sleep -Milliseconds 100
    } while ([DateTime]::UtcNow -lt $deadline)
    throw "Missing Network health control: $Name."
}

function Invoke-Control([string] $Name,
    [System.Windows.Automation.ControlType] $Type = [System.Windows.Automation.ControlType]::Button) {
    (Find-Control $Name $Type).
        GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 300
}

function Select-Page([string] $Name) {
    (Find-Control $Name ([System.Windows.Automation.ControlType]::ListItem)).
        GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Start-Sleep -Milliseconds 400
}

function Scroll-Control([string] $Id) {
    $condition = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::AutomationIdProperty, $Id)
    # Window resizes can briefly rebuild the UIA subtree, so poll instead of failing on the first lookup.
    $deadline = [DateTime]::UtcNow.AddSeconds(8)
    do {
        $element = $script:root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
        if ($element) {
            $pattern = $null
            if ($element.TryGetCurrentPattern([System.Windows.Automation.ScrollPattern]::Pattern, [ref] $pattern)) { return $pattern }
        }
        Start-Sleep -Milliseconds 100
    } while ([DateTime]::UtcNow -lt $deadline)
    throw "Missing scroll control: $Id."
}

function Show-Address([string] $Checkpoint) {
    # Offscreen or partly scrolled-out peers report clipped bounds, so size comparisons need the whole address visible.
    $scroll = Scroll-Control "NetworkHealthScroll"
    $viewport = $script:root.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::AutomationIdProperty,
            "NetworkHealthScroll")).Current.BoundingRectangle
    foreach ($percent in 0..40) {
        $scroll.SetScrollPercent(-1, [Math]::Min(100, $percent * 2.5))
        Start-Sleep -Milliseconds 100
        $element = Find-Address $Checkpoint
        $bounds = $element.Current.BoundingRectangle
        if (-not $element.Current.IsOffscreen -and $bounds.Height -gt 0 -and
            $bounds.Top -ge $viewport.Top -and $bounds.Bottom -le $viewport.Bottom) { return $element }
    }
    throw "Could not scroll diagram checkpoint $Checkpoint fully into view."
}

function Show-Controls([string[]] $Names, [string] $ScrollId = "NetworkHealthScroll") {
    $targets = {
        foreach ($name in $Names) {
            $script:root.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
                [System.Windows.Automation.PropertyCondition]::new(
                    [System.Windows.Automation.AutomationElement]::NameProperty, $name))
        }
    }
    $null = Show-UiRegressionScrollTargets -Description ($Names -join ", ") -GetWindow { $script:root } `
        -GetViewport { Find-ById $ScrollId } -GetTargets $targets
}

function Find-ById([string] $Id) {
    $condition = [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::AutomationIdProperty, $Id)
    $deadline = [DateTime]::UtcNow.AddSeconds(8)
    do {
        $element = $script:root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
        if ($element) { return $element }
        Start-Sleep -Milliseconds 100
    } while ([DateTime]::UtcNow -lt $deadline)
    throw "Missing element with automation ID: $Id."
}

function Assert-CompactHealthSummary {
    $card = Find-ById "NetworkHealthSummary"
    foreach ($element in $card.FindAll([System.Windows.Automation.TreeScope]::Descendants,
            [System.Windows.Automation.Condition]::TrueCondition)) {
        if ($element.Current.AutomationId -in @("NetworkHealthSummaryLastCheck", "NetworkHealthSummaryIncident",
                "NetworkHealthSummaryIncidentStorage") -or $element.Current.AutomationId -like "NetworkSummaryRawResult*") {
            throw "Detailed monitoring observations and incident history belong on Network health, not the landing card."
        }
    }
    foreach ($id in @("NetworkHealthSummaryState", "NetworkHealthSummaryDetail", "OpenNetworkHealthButton")) {
        $element = Find-ById $id
        if ($element.Current.IsOffscreen -or $element.Current.BoundingRectangle.IsEmpty) {
            throw "The compact Health card must retain a visible status, summary and navigation link: $id."
        }
    }
}

function Expand-HealthSection([string] $Id) {
    $pattern = (Find-ById $Id).GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
    if ($pattern.Current.ExpandCollapseState -ne [System.Windows.Automation.ExpandCollapseState]::Expanded) { $pattern.Expand() }
    Start-Sleep -Milliseconds 300
}

function Show-IncidentEvidenceLayout {
    # Containers such as the evidence StackPanel report no UI Automation bounds, so compare rendered leaves: the first
    # incident item and the evidence outcome line, scrolled into the Network health viewport together.
    $targets = {
        foreach ($id in @("NetworkIncidentStatus0", "NetworkIncidentEvidenceOutcome")) {
            $script:root.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
                [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::AutomationIdProperty, $id))
        }
    }
    $null = Show-UiRegressionScrollTargets -Description "Incident list and saved evidence" -GetWindow { $script:root } `
        -GetViewport {
            $script:root.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
                [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::AutomationIdProperty, "NetworkHealthScroll"))
        } -GetTargets $targets
    $item, $outcome = @(& $targets)
    $itemBounds = $item.Current.BoundingRectangle
    $outcomeBounds = $outcome.Current.BoundingRectangle
    if ($itemBounds.IsEmpty -or $outcomeBounds.IsEmpty) { throw "The incident list and saved evidence must both be rendered." }
    return $itemBounds, $outcomeBounds
}

function Assert-MonitorIndicatorContained {
    $window = Get-UiReviewWindowBounds $process.MainWindowHandle
    $indicator = (Find-ById "NetworkMonitorIndicator").Current
    $scan = (Find-ById "ScanButton").Current.BoundingRectangle
    $bounds = $indicator.BoundingRectangle
    if ($indicator.IsOffscreen -or $bounds.Left -lt $window.X -or $bounds.Right -gt $window.X + $window.Width -or
        ($bounds.Right -gt $scan.Left -and $bounds.Bottom -gt $scan.Top)) {
        throw "The monitoring dot must stay inside the title bar beside, not over, the scan action."
    }
}

function Find-Named([string] $Name) {
    $condition = [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty, $Name)
    $deadline = [DateTime]::UtcNow.AddSeconds(8)
    do {
        $element = $script:root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
        if ($element) { return $element }
        Start-Sleep -Milliseconds 100
    } while ([DateTime]::UtcNow -lt $deadline)
    throw "Missing Service status element: $Name."
}

function Assert-MonitoringChip([string] $Activity) {
    $activityElement = Find-ById "NetworkHealthMonitoringActivity"
    if ($activityElement.Current.Name -ne $Activity) {
        throw "The header must explicitly describe background checks: expected '$Activity', got '$($activityElement.Current.Name)'."
    }
    $title = (Find-Control "Network health" ([System.Windows.Automation.ControlType]::Text)).Current.BoundingRectangle
    $window = Get-UiReviewWindowBounds $process.MainWindowHandle
    foreach ($element in @($activityElement, (Find-ById "NetworkHealthState"))) {
        $bounds = $element.Current.BoundingRectangle
        if ($element.Current.IsOffscreen -or $bounds.IsEmpty -or $bounds.Width -le 0 -or $bounds.Height -le 0 -or
            $bounds.Left -lt $window.X -or $bounds.Right -gt $window.X + $window.Width -or
            ($bounds.Left -lt $title.Right -and $bounds.Right -gt $title.Left -and
                $bounds.Top -lt $title.Bottom -and $bounds.Bottom -gt $title.Top)) {
            throw "Background-check context and health verdict must stay readable inside the header without overlapping its title."
        }
    }
}

function Assert-PageWheelScrolling {
    [NetworkHealthReviewKeyboard]::AllowForeground()
    $null = [UiReviewNativeWindow]::SetForegroundWindow($process.MainWindowHandle)
    $null = Wait-UiRegressionState -Description "foreground Network health wheel target" -Condition {
        [UiReviewNativeWindow]::GetForegroundWindow() -eq $process.MainWindowHandle
    }
    $scroll = Scroll-Control "NetworkHealthScroll"
    foreach ($target in @("diagram", "header")) {
        $scroll.SetScrollPercent(-1, 0)
        Start-Sleep -Milliseconds 200
        $viewport = (Find-ById "NetworkHealthScroll").Current.BoundingRectangle
        $bounds = if ($target -eq "diagram") { (Find-ById "DiagramScroll").Current.BoundingRectangle }
            else { (Find-Control "Network health" ([System.Windows.Automation.ControlType]::Text)).Current.BoundingRectangle }
        $top = if ($target -eq "diagram") { [Math]::Max($bounds.Top, $viewport.Top) } else { $bounds.Top }
        $bottom = if ($target -eq "diagram") { [Math]::Min($bounds.Bottom, $viewport.Bottom) } else { $bounds.Bottom }
        if ($bottom -le $top) { throw "Wheel target is not visible: $target." }
        [System.Windows.Forms.Cursor]::Position = [System.Drawing.Point]::new(
            [int]($bounds.Left + 24), [int](($top + $bottom) / 2))
        Start-Sleep -Milliseconds 100
        [NetworkHealthReviewKeyboard]::Wheel(-120, $false)
        $null = Wait-UiRegressionState -Description "mouse wheel scrolls the page over the $target" -Condition {
            $scroll.Current.VerticalScrollPercent -gt 0
        }
        [NetworkHealthReviewKeyboard]::Wheel(120, $false)
        $null = Wait-UiRegressionState -Description "mouse wheel scrolls back up over the $target" -Condition {
            $scroll.Current.VerticalScrollPercent -eq 0
        }
    }
}

function Get-ServiceStatusEntryIds {
    $condition = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    @($script:root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $condition) |
        ForEach-Object { $_.Current.AutomationId } | Where-Object { $_ -like "ServiceStatusService-*" } |
        ForEach-Object { $_.Substring("ServiceStatusService-".Length) })
}

function Find-ServiceStatusId([string] $Id, [switch] $Optional) {
    $element = $script:root.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::AutomationIdProperty, $Id))
    if (-not $element -and -not $Optional) { throw "Missing Service status element: $Id." }
    return $element
}

function Show-ServiceStatusIds([string[]] $Ids) {
    $targets = {
        foreach ($id in $Ids) { Find-ServiceStatusId $id }
    }
    $null = Show-UiRegressionScrollTargets -Description ($Ids -join ", ") -GetWindow { $script:root } `
        -GetViewport { Find-ServiceStatusId "ServiceStatusScroll" } -GetTargets $targets
}

function Open-ServiceStatusFromNetwork([switch] $ViaBack) {
    # Narrow windows collapse the sidebar, so the enlarged-text check returns to Network through Health's Back action.
    if ($ViaBack) { Invoke-Control "Back to Network" } else { Select-Page Network }
    Show-Controls @("Open service status") "NetworkPage"
    Invoke-Control "Open service status" ([System.Windows.Automation.ControlType]::Hyperlink)
    $null = Wait-UiRegressionState -Description "controlled provider reports" -Condition { (Get-ServiceStatusEntryIds).Count -eq 12 }
}

function Test-ServiceStatusPage([string] $ScreenshotName) {
    Select-Page Network
    # The section cards follow the identity card, so a short window must scroll them into view first.
    Show-Controls @("Open network health", "View network activity", "Open service status") "NetworkPage"
    $open = Find-Control "Open service status" ([System.Windows.Automation.ControlType]::Hyperlink)
    $openHealth = (Find-Control "Open network health" ([System.Windows.Automation.ControlType]::Hyperlink)).Current.BoundingRectangle
    $openActivity = (Find-Control "View network activity" ([System.Windows.Automation.ControlType]::Hyperlink)).Current.BoundingRectangle
    if ($open.Current.IsOffscreen -or -not ($openHealth.Left -lt $openActivity.Left -and $openActivity.Left -lt $open.Current.BoundingRectangle.Left)) {
        throw "Network must show Health, Activity and Service status section cards side by side in sidebar order."
    }
    $healthCard = (Find-ById "NetworkHealthSummary").Current.BoundingRectangle
    $connectionCard = Find-ById "NetworkConnectionDetails"
    $connectionBounds = $connectionCard.Current.BoundingRectangle
    $scale = [UiReviewNativeWindow]::GetDpiForWindow($process.MainWindowHandle) / 96.0
    if ($healthCard.IsEmpty -or $connectionBounds.IsEmpty -or $connectionCard.Current.IsOffscreen -or
        [Math]::Abs(($connectionBounds.Top - $healthCard.Bottom) / $scale - 16) -gt 1) {
        throw "Connection details must follow the side-by-side section cards with a 16-DIP gap, without spacing from empty stacking rows."
    }
    $null = Find-Control "Not checked yet" ([System.Windows.Automation.ControlType]::Text)
    Invoke-Control "Open service status" ([System.Windows.Automation.ControlType]::Hyperlink)
    $refresh = Find-Control "Refresh provider reports" ([System.Windows.Automation.ControlType]::Button)
    $null = Wait-UiRegressionState -Description "Refresh reports keyboard focus on open" -Condition { $refresh.Current.HasKeyboardFocus }
    $null = Find-Control "Back to Network" ([System.Windows.Automation.ControlType]::Button)
    $null = Wait-UiRegressionState -Description "controlled provider reports" -Condition { (Get-ServiceStatusEntryIds).Count -eq 12 }
    $null = Find-Control "1 incident reported $([char]0x00B7) 3 feeds without current data" ([System.Windows.Automation.ControlType]::Text)
    foreach ($text in @("All providers", "Providers needing attention")) {
        if ($script:root.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
            [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty, $text))) {
            throw "The six-provider list needs no filter; '$text' must not appear."
        }
    }
    if ((Find-ServiceStatusId "ServiceStatusCoverage").Current.Name -ne "8 services with no incidents reported") {
        throw "The provider directory must count only current all-clear reports, not incidents or feed problems."
    }
    $attentionIds = @($script:root.FindAll([System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.Condition]::TrueCondition) |
        ForEach-Object { $_.Current.AutomationId } | Where-Object { $_ -like "ServiceStatusAttentionHeadline-*" })
    if ((($attentionIds | Sort-Object) -join ",") -ne
        ((@("ServiceStatusAttentionHeadline-google-cloud", "ServiceStatusAttentionHeadline-cloudflare-network",
            "ServiceStatusAttentionHeadline-cloudflare-dns", "ServiceStatusAttentionHeadline-github-actions") | Sort-Object) -join ",")) {
        throw "Needs attention must promote the incident and each unavailable, outdated or unreadable feed, never healthy reports."
    }
    foreach ($entryId in @("google-cloud", "cloudflare-network", "cloudflare-dns", "github-actions")) {
        $null = Find-ServiceStatusId "ServiceStatusAttentionSelect-$entryId"
        $null = Find-ServiceStatusId "ServiceStatusAttentionLink-$entryId"
    }
    if ($ScreenshotDirectory) {
        Save-UiReviewWindowScreenshot $process.MainWindowHandle (Join-Path $ScreenshotDirectory "$ScreenshotName.png")
    }
    # Each chip binds its symbol, service, age and category; the directory may scroll below attention cards.
    Show-ServiceStatusIds @("ServiceStatusLink-microsoft-outlook", "ServiceStatusLink-microsoft-azure")
    $outlookName = (Find-ServiceStatusId "ServiceStatusService-microsoft-outlook").Current.BoundingRectangle
    $outlookState = (Find-ServiceStatusId "ServiceStatusReport-microsoft-outlook").Current.BoundingRectangle
    if ([Math]::Abs(($outlookName.Top + $outlookName.Bottom) / 2 - ($outlookState.Top + $outlookState.Bottom) / 2) -gt 6 -or
        $outlookState.Right -ge $outlookName.Left) {
        throw "Each service's status symbol must sit before its name on the same line."
    }
    $null = Find-ServiceStatusId "ServiceStatusTime-google-cloud"
    if ((Find-ServiceStatusId "ServiceStatusTime-google-cloud").Current.Name -ne "4 minutes ago" -or
        (Find-ServiceStatusId "ServiceStatusTime-microsoft-outlook").Current.Name -ne "now") {
        throw "Provider ages must use relative minutes, with ages below two minutes shown as now."
    }
    $outlookTime = (Find-ServiceStatusId "ServiceStatusTime-microsoft-outlook").Current.BoundingRectangle
    if ($outlookTime.Left -lt $outlookName.Right -or
        $outlookState.Height -le $outlookTime.Height) {
        throw "Healthy checkmarks must be larger than age text, with the age following the service name."
    }
    foreach ($entryId in Get-ServiceStatusEntryIds) {
        Show-ServiceStatusIds @("ServiceStatusLink-$entryId", "ServiceStatusMessage-$entryId")
        $linkBounds = (Find-ServiceStatusId "ServiceStatusLink-$entryId").Current.BoundingRectangle
        $stateBounds = (Find-ServiceStatusId "ServiceStatusState-$entryId").Current.BoundingRectangle
        $symbolGap = ($linkBounds.Left - $stateBounds.Right) / $scale
        if ($symbolGap -lt 0 -or $symbolGap -gt 8) {
            throw "Service $entryId must keep its status symbol within 8 DIPs before its link."
        }
        $messageBounds = (Find-ServiceStatusId "ServiceStatusMessage-$entryId").Current.BoundingRectangle
        $reportBounds = (Find-ServiceStatusId "ServiceStatusReport-$entryId").Current.BoundingRectangle
        $categoryBounds = (Find-ServiceStatusId "ServiceStatusCategory-$entryId").Current.BoundingRectangle
        if ([Math]::Abs($messageBounds.Left - $linkBounds.Left) -gt 1 -or
            $messageBounds.Top -lt $linkBounds.Bottom -or $reportBounds.Height / $scale -gt 26 -or
            $categoryBounds.Height / $scale -gt 26) {
            throw "Service $entryId must keep its category and trimmed status on one secondary line inside the chip."
        }
    }
    foreach ($provider in @("Microsoft", "Google", "Amazon", "Cloudflare", "Apple", "GitHub")) {
        Show-ServiceStatusIds @("ServiceStatusProvider-$provider")
        $providerName = Find-ServiceStatusId "ServiceStatusProvider-$provider"
        if ($providerName.Current.IsOffscreen) { throw "Provider name with initial badge must remain visible: $provider." }
        $expander = (Find-ServiceStatusId "ServiceStatusProviderReports-$provider").GetCurrentPattern(
            [System.Windows.Automation.ExpandCollapsePattern]::Pattern)
        if ($expander.Current.ExpandCollapseState -ne [System.Windows.Automation.ExpandCollapseState]::Collapsed) {
            throw "Provider details must start collapsed: $provider."
        }
    }
    if ($script:root.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::AutomationIdProperty, "ServiceStatusTime-github-actions"))) {
        throw "An unavailable feed must not show a provider report time."
    }
    foreach ($headline in @("No incidents reported", "Degraded service", "Feed unavailable", "Report outdated", "Feed unreadable")) {
        $null = Find-Control $headline ([System.Windows.Automation.ControlType]::Text)
    }
    foreach ($text in @("Source pending", "Official page only", "Not monitored")) {
        if ($script:root.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
            [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty, $text))) {
            throw "Every Service status entry is monitored; '$text' must not appear."
        }
    }
    foreach ($link in @("Status page for Amazon Ring (opens in browser)", "Status page for Microsoft Outlook.com (opens in browser)",
        "Status page for Apple iCloud (opens in browser)")) {
        $null = Find-Control $link ([System.Windows.Automation.ControlType]::Hyperlink)
    }
    Show-ServiceStatusIds @("ServiceStatusLink-microsoft-outlook", "ServiceStatusLink-microsoft-azure")
    $outlook = (Find-ServiceStatusId "ServiceStatusLink-microsoft-outlook").Current.BoundingRectangle
    $azure = (Find-ServiceStatusId "ServiceStatusLink-microsoft-azure").Current.BoundingRectangle
    $name = (Find-ServiceStatusId "ServiceStatusService-microsoft-outlook").Current.BoundingRectangle
    if (($azure.Top -lt $outlook.Bottom -and $azure.Left -le $outlook.Right) -or $outlook.Right - $name.Right -gt 40) {
        throw "A provider's service chips must sit side by side or stack without overlap, keeping link icons beside their names."
    }
    if ($ScreenshotDirectory) {
        Save-UiReviewWindowScreenshot $process.MainWindowHandle (Join-Path $ScreenshotDirectory "$ScreenshotName-directory.png")
    }
    Show-ServiceStatusIds @("ServiceStatusAttentionSelect-google-cloud")
    (Find-ServiceStatusId "ServiceStatusAttentionSelect-google-cloud").GetCurrentPattern(
        [System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    $null = Wait-UiRegressionState -Description "attention card opens Google Cloud details" -Condition {
        $title = Find-ServiceStatusId "ServiceStatusDetailsTitle" -Optional
        $title -and $title.Current.Name -eq "Google Google Cloud - Infrastructure"
    }
    $google = (Find-ServiceStatusId "ServiceStatusProviderReports-Google").GetCurrentPattern(
        [System.Windows.Automation.ExpandCollapsePattern]::Pattern)
    if ($google.Current.ExpandCollapseState -ne [System.Windows.Automation.ExpandCollapseState]::Expanded) {
        throw "Attention-card details must open inside the matching provider."
    }
    Show-ServiceStatusIds @("ServiceStatusState-github-actions")
    (Find-ServiceStatusId "ServiceStatusState-github-actions").GetCurrentPattern(
        [System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    $null = Wait-UiRegressionState -Description "details follow the selected service" -Condition {
        $title = Find-ServiceStatusId "ServiceStatusDetailsTitle" -Optional
        $recovery = Find-ServiceStatusId "ServiceStatusDetailsRecovery" -Optional
        $title -and $recovery -and $title.Current.Name -eq "GitHub Actions - Infrastructure" -and
            $recovery.Current.Name -like "Service status is unknown*"
    }
    if ($google.Current.ExpandCollapseState -ne [System.Windows.Automation.ExpandCollapseState]::Collapsed) {
        throw "Opening another provider must collapse the previous inspector."
    }
    $github = (Find-ServiceStatusId "ServiceStatusProviderReports-GitHub").GetCurrentPattern(
        [System.Windows.Automation.ExpandCollapsePattern]::Pattern)
    $github.Collapse()
    $window = Get-UiReviewWindowBounds $process.MainWindowHandle
    $refreshBounds = $refresh.Current.BoundingRectangle
    if ($refresh.Current.IsOffscreen -or $refreshBounds.Right -gt $window.X + $window.Width) {
        throw "Refresh reports must stay fully reachable at this window size."
    }
}

function Test-ServiceStatusTextContrast([string] $Mode) {
    $path = Join-Path ([System.IO.Path]::GetTempPath()) "fingvibe-service-status-contrast-$([Guid]::NewGuid().ToString('N')).png"
    try {
        $window = Get-UiReviewWindowBounds $process.MainWindowHandle
        foreach ($id in @("ServiceStatusReport-microsoft-outlook", "ServiceStatusReport-microsoft-azure", "ServiceStatusAttentionHeadline-google-cloud")) {
            # Attention cards and chips need not share one viewport, especially with enlarged text.
            Show-ServiceStatusIds @($id)
            Save-UiReviewWindowScreenshot $process.MainWindowHandle $path
            $bitmap = [System.Drawing.Bitmap]::new($path)
            try {
                $element = $script:root.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
                    [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::AutomationIdProperty, $id))
                if (-not $element -or $element.Current.IsOffscreen) { throw "$Mode Service status text is not visible: $id." }
                $bounds = $element.Current.BoundingRectangle
                $left = [Math]::Max(0, [int]($bounds.Left - $window.Left)); $top = [Math]::Max(0, [int]($bounds.Top - $window.Top))
                $right = [Math]::Min($bitmap.Width - 1, [int]($bounds.Right - $window.Left)); $bottom = [Math]::Min($bitmap.Height - 1, [int]($bounds.Bottom - $window.Top))
                $darkest = 1.0; $lightest = 0.0
                for ($y = $top; $y -le $bottom; $y++) {
                    for ($x = $left; $x -le $right; $x++) {
                        $pixel = $bitmap.GetPixel($x, $y)
                        $channels = foreach ($channel in @($pixel.R, $pixel.G, $pixel.B)) {
                            $value = $channel / 255.0
                            if ($value -le 0.04045) { $value / 12.92 } else { [Math]::Pow(($value + 0.055) / 1.055, 2.4) }
                        }
                        $luminance = 0.2126 * $channels[0] + 0.7152 * $channels[1] + 0.0722 * $channels[2]
                        $darkest = [Math]::Min($darkest, $luminance); $lightest = [Math]::Max($lightest, $luminance)
                    }
                }
                $ratio = ($lightest + 0.05) / ($darkest + 0.05)
                if ($ratio -lt 3) { throw "$Mode Service status text $id renders at contrast $([Math]::Round($ratio, 2)):1, below 3:1." }
            }
            finally { $bitmap.Dispose() }
        }
    }
    finally {
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
    }
}

function Find-Address([string] $Checkpoint) {
    $condition = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::AutomationIdProperty, "DiagramAddress$Checkpoint")
    $element = $script:root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
    if (-not $element) { throw "Missing diagram checkpoint address: $Checkpoint." }
    return $element
}

function Start-ReviewProcess {
    $script:process = Start-Process -FilePath $AppPath -PassThru
    $deadline = [DateTime]::UtcNow.AddSeconds(15)
    do {
        Start-Sleep -Milliseconds 200
        $process.Refresh()
        if ($process.HasExited) { throw "App exited with code $($process.ExitCode)." }
    } while ($process.MainWindowHandle -eq 0 -and [DateTime]::UtcNow -lt $deadline)
    if ($process.MainWindowHandle -eq 0) { throw "App did not open a window." }
    [NetworkHealthReviewKeyboard]::AllowForeground()
    $deadline = [DateTime]::UtcNow.AddSeconds(5)
    do {
        $null = [UiReviewNativeWindow]::SetForegroundWindow($process.MainWindowHandle)
        Start-Sleep -Milliseconds 100
    } while ([UiReviewNativeWindow]::GetForegroundWindow() -ne $process.MainWindowHandle -and [DateTime]::UtcNow -lt $deadline)
    Initialize-UiReviewWindow $process.MainWindowHandle
    $area = [System.Windows.Forms.Screen]::FromHandle($process.MainWindowHandle).WorkingArea
    $null = [UiReviewNativeWindow]::SetWindowPos(
        $process.MainWindowHandle, [IntPtr]::Zero, $area.Left, $area.Top,
        [Math]::Min($WindowWidth, $area.Width), [Math]::Min(720, $area.Height), 0x0044)
    Start-Sleep -Milliseconds 400
    $script:root = [System.Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
}

function Stop-ReviewProcess {
    if ($null -ne $process -and -not $process.HasExited) {
        $null = $process.CloseMainWindow()
        if (-not $process.WaitForExit(5000)) { Stop-Process -Id $process.Id }
    }
    $script:process = $null
}

try {
    Start-ReviewProcess
    if ((Find-ById "NetworkMonitorIndicator").Current.Name -notlike "Network monitoring: Monitoring off. No raw check has completed yet.*") {
        throw "The header dot must announce Monitoring off without implying health."
    }
    Assert-MonitorIndicatorContained
    Select-Page Network
    Select-Page "Health"
    foreach ($heading in     @("Monitoring off", "Background monitoring", "Diagnostic setup", "Network path and status", "Last run results")) {
        $null = Find-Control $heading ([System.Windows.Automation.ControlType]::Text)
    }
    $null = Find-Control "Background health checks are not running, so there is no current health result. This is not a healthy state." ([System.Windows.Automation.ControlType]::Text)
    $null = Find-Control "Back to Network" ([System.Windows.Automation.ControlType]::Button)
    $run = Find-Control "Run network diagnostics" ([System.Windows.Automation.ControlType]::Button)
    $null = Wait-UiRegressionState -Description "Run diagnostics keyboard focus on open" -Condition { $run.Current.HasKeyboardFocus }
    Assert-PageWheelScrolling
        $hopsText = "Every hop from the latest Run diagnostics on this page. Background monitoring results are in Background monitoring below."
        foreach ($sectionId in @("NetworkHealthCheckpointsSection", "NetworkHealthTracerouteSection", "NetworkHealthIncidentsSection")) {
            if ((Find-ById $sectionId).GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Current.ExpandCollapseState -ne
                [System.Windows.Automation.ExpandCollapseState]::Collapsed) {
                throw "Health result sets must start collapsed so the page opens without scrolling: $sectionId."
            }
        }
        $null = Find-Control "Traceroute toward 1.1.1.1" ([System.Windows.Automation.ControlType]::Text)
        $null = Find-ById "NetworkHealthTracerouteSummary"
        Expand-HealthSection "NetworkHealthCheckpointsSection"
        $null = Find-Control $hopsText ([System.Windows.Automation.ControlType]::Text)
    Expand-HealthSection "NetworkHealthConnectionChecks"
    $wan = Find-Control "Router WAN IPv4 address" ([System.Windows.Automation.ControlType]::Edit)
    $value = $wan.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
    $value.SetValue("bad-address")
    $null = Find-Control "WAN input/settings error: Enter an IPv4 address as four decimal octets (for example, 203.0.113.10), or leave it blank. The previously saved valid value was not replaced." ([System.Windows.Automation.ControlType]::Text)
    $value.SetValue("203.0.113.10")
    $value.SetValue("")
    $scroll = Scroll-Control "NetworkHealthScroll"
    Show-Controls @("Run network diagnostics")
    Invoke-Control "Run network diagnostics"
    $null = Find-Control "UI-review mode does not send diagnostic probes." ([System.Windows.Automation.ControlType]::Text)
    if ($script:root.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::AutomationIdProperty, "NetworkHealthScroll")).Current.ItemStatus -ne "Idle") {
        throw "The inactive diagnostic surface must publish an observable Idle state."
    }
    if ((Find-Control "Cancel network diagnostics" ([System.Windows.Automation.ControlType]::Button)).Current.IsEnabled) {
        throw "UI review incorrectly started diagnostic network activity."
    }
    if ($ScreenshotDirectory) {
        $null = New-Item -ItemType Directory -Path $ScreenshotDirectory -Force
        Save-UiReviewWindowScreenshot $process.MainWindowHandle (Join-Path $ScreenshotDirectory "network-health-ready.png")
    }
    if (-not $scroll.Current.VerticallyScrollable) { throw "Network health page must scroll at ordinary window sizes." }
    $scroll.SetScrollPercent(-1, 0)
    Start-Sleep -Milliseconds 200
    $state = Find-Control "Monitoring off" ([System.Windows.Automation.ControlType]::Text)
    $pathHeading = Find-Control "Network path and status" ([System.Windows.Automation.ControlType]::Text)
    $runBounds = $run.Current.BoundingRectangle
    $headingBounds = $pathHeading.Current.BoundingRectangle
    if ($run.Current.IsOffscreen -or $state.Current.IsOffscreen -or
        $runBounds.Top -ge $headingBounds.Bottom -or $runBounds.Bottom -le $headingBounds.Top -or
        $runBounds.Left -le $headingBounds.Right -or
        $state.Current.BoundingRectangle.Bottom -ge $headingBounds.Top) {
        throw "Monitoring state must be visible in the header and Run diagnostics must sit in the network path heading row."
    }
    Assert-MonitoringChip "Background checks off"
    $null = Find-Control "Monitor network health" ([System.Windows.Automation.ControlType]::Button)
    Show-Controls @("Network path and status", "Ready / not tested")
    $null = Find-Control "LAN peers" ([System.Windows.Automation.ControlType]::Text)
    $peerHeading = Find-Control "Selected peer" ([System.Windows.Automation.ControlType]::Text)
    $peerBounds = (Find-Address LanPeer).Current.BoundingRectangle
    $gatewayBounds = (Find-Address Gateway).Current.BoundingRectangle
    $wanBounds = (Find-Address RouterWan).Current.BoundingRectangle
    if ($peerHeading.Current.BoundingRectangle.Bottom -ge $peerBounds.Top -or
        $peerBounds.Bottom -ge $gatewayBounds.Top -or
        [Math]::Abs(($peerBounds.Left - 15) - ($gatewayBounds.Right + $wanBounds.Left) / 2) -gt 2) {
        throw "The selected peer checkpoint must be below its icon/title and directly above the router, not on the decorative branch."
    }
    if ($ScreenshotDirectory) {
        Save-UiReviewWindowScreenshot $process.MainWindowHandle (Join-Path $ScreenshotDirectory "network-health-diagram.png")
        $bitmap = [System.Drawing.Bitmap]::new((Join-Path $ScreenshotDirectory "network-health-diagram.png"))
        try {
            $windowBounds = Get-UiReviewWindowBounds $process.MainWindowHandle
            $addressBounds = (Find-Address Loopback).Current.BoundingRectangle
            $scale = [UiReviewNativeWindow]::GetDpiForWindow($process.MainWindowHandle) / 96.0
            $portBounds = (Find-ById "DiagramPortLoopback").Current.BoundingRectangle
            $x = [int][Math]::Round($portBounds.Left - 4 * $scale - $windowBounds.Left)
            $y = [int][Math]::Round($addressBounds.Bottom - 20 * $scale - $windowBounds.Top)
            $center = $bitmap.GetPixel($x + [int](11 * $scale), $y).ToArgb()
            $outline = $bitmap.GetPixel($x + [int](5 * $scale), $y).ToArgb()
            $background = $bitmap.GetPixel($x + [int](23 * $scale), $y).ToArgb()
            if ($center -ne $background -or $outline -eq $background) {
                throw "The left untested port must remain a hollow circle beside its IP label."
            }
            $rightBounds = (Find-Address LocalAddress).Current.BoundingRectangle
            $rightX = [int][Math]::Round($rightBounds.Left - $windowBounds.Left)
            $rightY = [int][Math]::Round($rightBounds.Bottom - 20 * $scale - $windowBounds.Top)
            $rightCenter = $bitmap.GetPixel($rightX - [int](11 * $scale), $rightY).ToArgb()
            $rightOutline = $bitmap.GetPixel($rightX - [int](17 * $scale), $rightY).ToArgb()
            $rightBackground = $bitmap.GetPixel($rightX - [int](11 * $scale), $rightY - [int](11 * $scale)).ToArgb()
            if ($rightCenter -ne $rightBackground -or $rightOutline -eq $rightBackground -or
                $addressBounds.Right -ge $rightBounds.Left -or [Math]::Abs($addressBounds.Top - $rightBounds.Top) -gt 2 * $scale) {
                throw "The right untested port must be a hollow circle before its IP label, horizontally opposite the left port."
            }
            if ($addressBounds.Top -le $windowBounds.Top + $y -or $rightBounds.Top -le $windowBounds.Top + $rightY) {
                throw "Port IP text must sit below the straight connector baseline."
            }
            $foundStraightLine = $false
            foreach ($delta in -2..2) {
                $continuous = $true
                foreach ($fraction in @(0.15, 0.5, 0.85)) {
                    $lineX = $rightX + [int](($gatewayBounds.Right - $rightBounds.Left) * $fraction)
                    $line = $bitmap.GetPixel($lineX, $rightY + [int]($delta * $scale)).ToArgb()
                    $aboveLine = $bitmap.GetPixel($lineX, $rightY - [int](11 * $scale)).ToArgb()
                    if ($line -eq $aboveLine) { $continuous = $false; break }
                }
                if ($continuous) { $foundStraightLine = $true; break }
            }
            if (-not $foundStraightLine) {
                throw "The rendered PC-to-router connector must be straight across the IP-label and device-gap columns."
            }
        }
        finally { $bitmap.Dispose() }
    }
    $expectedAddresses = @{
        Loopback = "127.0.0.1"; LocalAddress = "127.0.0.1"; Gateway = "Not supplied"; RouterWan = "Not supplied"
        Hop2 = "Not observed"; CloudflarePing = "1.1.1.1"; CloudflareDns = "1.1.1.1"; GooglePing = "8.8.8.8"; GoogleDns = "8.8.8.8"
        LanPeer = "Not supplied"
    }
    foreach ($checkpoint in $expectedAddresses.Keys) {
        if ((Find-Address $checkpoint).Current.Name -ne $expectedAddresses[$checkpoint]) {
            throw "Diagram $checkpoint uses the wrong target/responder address."
        }
        $condition = [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::AutomationIdProperty, "DiagramCheckpoint$checkpoint")
        $description = $script:root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
        if (-not $description) { throw "Missing port description: $checkpoint." }
        $text = $description.GetCurrentPattern([System.Windows.Automation.TextPattern]::Pattern).DocumentRange.GetText(-1)
        if ($text -match '\((left|right)\)') { throw "Visible port descriptions must not include left/right suffixes: $checkpoint." }
    }
    Show-Controls @("Network path and status", "Ready / not tested")
    $local = (Find-Address LocalAddress).Current.BoundingRectangle
    $diagramScroll = Scroll-Control "DiagramScroll"
    if ($diagramScroll.Current.HorizontallyScrollable) { $diagramScroll.SetScrollPercent(100, -1); Start-Sleep -Milliseconds 200 }
    $google = (Find-Address GooglePing).Current.BoundingRectangle
    $cloudflare = (Find-Address CloudflarePing).Current.BoundingRectangle
    if ([Math]::Abs($google.Bottom - $local.Bottom) -gt 2 -or $cloudflare.Top -ge $google.Top) {
        throw "Provider checkpoints must be raised, with Google aligned to the local checkpoint baseline."
    }
    if ($diagramScroll.Current.HorizontallyScrollable) { $diagramScroll.SetScrollPercent(0, -1); Start-Sleep -Milliseconds 200 }
    # Verify the summary leads directly into the detailed results, before supporting settings and monitoring.
    $scroll = Scroll-Control "NetworkHealthScroll"
    $summaryFirst = $null; $detailsFirst = $null
    foreach ($percent in 0..20) {
        $scroll.SetScrollPercent(-1, $percent * 5)
        Start-Sleep -Milliseconds 100
        $summary = Find-Control "Ready / not tested" ([System.Windows.Automation.ControlType]::Text)
        $details = Find-ById "NetworkHealthCheckpointsSection"
        if ($null -eq $summaryFirst -and -not $summary.Current.IsOffscreen) { $summaryFirst = $percent }
        if ($null -eq $detailsFirst -and -not $details.Current.IsOffscreen) { $detailsFirst = $percent }
        if (-not $summary.Current.IsOffscreen -and -not $details.Current.IsOffscreen -and
            $summary.Current.BoundingRectangle.Bottom -ge $details.Current.BoundingRectangle.Top) {
            throw "The status summary must be visible above detailed diagnostics."
        }
        if ($null -ne $detailsFirst) { break }
    }
    if ($null -eq $summaryFirst -or $null -eq $detailsFirst -or $summaryFirst -gt $detailsFirst) {
        throw "The status summary must be visible above detailed diagnostics."
    }
    Show-Controls @("Ready / not tested")
    $summaryLeft = (Find-Control "Ready / not tested" ([System.Windows.Automation.ControlType]::Text)).Current.BoundingRectangle.Left
    if ([Math]::Abs((Find-Address Loopback).Current.BoundingRectangle.Left - ($summaryLeft - 12)) -gt 2) {
        throw "The leftmost visible diagram label must align with the summary surface, not retain an internal left gutter."
    }
    $scroll.SetScrollPercent(-1, 0)
    Test-ServiceStatusPage "service-status"
    $refresh = Find-Control "Refresh provider reports" ([System.Windows.Automation.ControlType]::Button)
    $refresh.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    $retrieval = $script:root.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::AutomationIdProperty, "ServiceStatusRetrieval"))
    $null = Wait-UiRegressionState -Description "Refresh reports completes with a retrieval time" -Condition {
        $refresh.Current.IsEnabled -and $retrieval.Current.Name -eq "Updated now" -and (Get-ServiceStatusEntryIds).Count -eq 12
    }
    $bounds = Get-UiReviewWindowBounds $process.MainWindowHandle
    $null = [UiReviewNativeWindow]::SetWindowPos(
        $process.MainWindowHandle, [IntPtr]::Zero, $bounds.X, $bounds.Y, 640, 600, 0x0044)
    # Narrow windows stack both contained chips, keeping category labels inside them.
    Show-ServiceStatusIds @("ServiceStatusLink-microsoft-outlook", "ServiceStatusLink-microsoft-azure")
    $null = Wait-UiRegressionState -Description "narrow Service status stacks category labels" -Condition {
        $outlook = (Find-ServiceStatusId "ServiceStatusLink-microsoft-outlook").Current.BoundingRectangle
        $azure = (Find-ServiceStatusId "ServiceStatusLink-microsoft-azure").Current.BoundingRectangle
        $azure.Top -gt $outlook.Bottom
    }
    $narrowWindow = Get-UiReviewWindowBounds $process.MainWindowHandle
    foreach ($id in @("ServiceStatusService-microsoft-outlook", "ServiceStatusLink-microsoft-outlook", "ServiceStatusLink-microsoft-azure")) {
        $element = Find-ServiceStatusId $id
        if ($element.Current.BoundingRectangle.Right -gt $narrowWindow.X + $narrowWindow.Width) {
            throw "Narrow Service status entries must stack within the window: $id."
        }
    }
    $narrowRefresh = $refresh.Current
    if ($narrowRefresh.IsOffscreen -or $narrowRefresh.BoundingRectangle.Right -gt $narrowWindow.X + $narrowWindow.Width) {
        throw "Refresh reports must stay fully reachable in a narrow window."
    }
    if ($ScreenshotDirectory) {
        Save-UiReviewWindowScreenshot $process.MainWindowHandle (Join-Path $ScreenshotDirectory "service-status-narrow.png")
    }
    $null = [UiReviewNativeWindow]::SetWindowPos(
        $process.MainWindowHandle, [IntPtr]::Zero, $bounds.X, $bounds.Y, $bounds.Width, $bounds.Height, 0x0044)
    Start-Sleep -Milliseconds 300
    Invoke-Control "Back to Network"
    $openServiceStatus = Find-Control "Open service status" ([System.Windows.Automation.ControlType]::Hyperlink)
    $null = Wait-UiRegressionState -Description "Back to Network restores Service status card focus" -Condition {
        $openServiceStatus.Current.HasKeyboardFocus
    }
    $null = Find-Control "3 providers need attention" ([System.Windows.Automation.ControlType]::Text)
    Select-Page "Health"
    if ((Find-Control "Cancel network diagnostics" ([System.Windows.Automation.ControlType]::Button)).Current.IsEnabled) {
        throw "Service status interactions must not start local diagnostics."
    }
    $bounds = Get-UiReviewWindowBounds $process.MainWindowHandle
    $null = [UiReviewNativeWindow]::SetWindowPos(
        $process.MainWindowHandle, [IntPtr]::Zero, $bounds.X, $bounds.Y, 640, 600, 0x0044)
    Start-Sleep -Milliseconds 400
    if (-not (Scroll-Control "DiagramScroll").Current.HorizontallyScrollable) {
        throw "The illustrative diagram must remain horizontally scrollable in a narrow window."
    }
    Assert-PageWheelScrolling
    $diagramScroll = Scroll-Control "DiagramScroll"
    $diagramBounds = (Find-ById "DiagramScroll").Current.BoundingRectangle
    $viewport = (Find-ById "NetworkHealthScroll").Current.BoundingRectangle
    [System.Windows.Forms.Cursor]::Position = [System.Drawing.Point]::new(
        [int]($diagramBounds.Left + 24), [int](([Math]::Max($diagramBounds.Top, $viewport.Top) + [Math]::Min($diagramBounds.Bottom, $viewport.Bottom)) / 2))
    Start-Sleep -Milliseconds 100
    $pagePercent = $scroll.Current.VerticalScrollPercent
    [NetworkHealthReviewKeyboard]::Wheel(120, $true)
    $null = Wait-UiRegressionState -Description "horizontal wheel still pans the narrow diagram" -Condition {
        $diagramScroll.Current.HorizontalScrollPercent -gt 0
    }
    if ($scroll.Current.VerticalScrollPercent -ne $pagePercent) {
        throw "Horizontal diagram input must not scroll the page vertically."
    }
    $diagramScroll.SetScrollPercent(0, -1)
    $scroll.SetScrollPercent(-1, 0)
    Start-Sleep -Milliseconds 300
    $narrowWindow = Get-UiReviewWindowBounds $process.MainWindowHandle
    $narrowRun = (Find-Control "Run network diagnostics" ([System.Windows.Automation.ControlType]::Button)).Current
    if ($narrowRun.IsOffscreen -or $narrowRun.BoundingRectangle.Right -gt $narrowWindow.X + $narrowWindow.Width) {
        throw "Run diagnostics must stay fully reachable in a narrow window."
    }
    $null = [UiReviewNativeWindow]::SetWindowPos(
        $process.MainWindowHandle, [IntPtr]::Zero, $bounds.X, $bounds.Y, $bounds.Width, $bounds.Height, 0x0044)
    Show-Controls @("Selected peer")
    $peerPhase = Start-UiRegressionPhase -Name "Network health selected-peer states and accessibility"
    foreach ($state in @(2, 3, 4)) {
        $address = if ($state -eq 4) { $null } else { "192.0.2.42" }
        $latency = if ($state -eq 2) { 3 } else { $null }
        @{ Address = $address; State = $state; Latency = $latency } |
            ConvertTo-Json | Set-Content -LiteralPath $peerPath
        Invoke-Control "Run network diagnostics"
        $expected = switch ($state) {
            2 { "Selected LAN peer: 192.0.2.42; Responded - 3 ms" }
            3 { "Selected LAN peer: 192.0.2.42; Unanswered" }
            4 { "Selected LAN peer: Not supplied; Unavailable" }
        }
        $null = Find-Control $expected ([System.Windows.Automation.ControlType]::Text)
        if ((Find-Address LanPeer).Current.Name -ne $(if ($address) { $address } else { "Not supplied" })) {
            throw "The peer must show only its selected IPv4 address or explicit unavailability."
        }
        $peerDetail = @($script:root.FindAll([System.Windows.Automation.TreeScope]::Descendants,
            [System.Windows.Automation.PropertyCondition]::new(
                [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                [System.Windows.Automation.ControlType]::Text)) |
            Where-Object { $_.Current.Name.StartsWith("Selected LAN peer - ") })
        if ($peerDetail.Count -ne 1 -or
            ($state -eq 4 -and $peerDetail[0].Current.Name -notlike "*Scan the selected LAN first*") -or
            ($address -and $peerDetail[0].Current.Name -notlike "*$address*")) {
            throw "Detailed diagnostics must include the same peer or unavailable scan-first guidance."
        }
        if ($ScreenshotDirectory -and $state -ne 4) {
            Save-UiReviewWindowScreenshot $process.MainWindowHandle (Join-Path $ScreenshotDirectory "network-health-peer-$state.png")
        }
    }
    $scroll.SetScrollPercent(-1, 0)
    Start-Sleep -Milliseconds 400
    Invoke-Control "Back to Network"
    Select-Page "Health"
    if ((Find-Control "Router WAN IPv4 address" ([System.Windows.Automation.ControlType]::Edit)).
        GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value -ne "") {
        throw "UI-review mode reused an unsaved WAN value."
    }
    Select-Page Overview
    Select-Page Tools
    $healthCardCondition = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::AutomationIdProperty, "NetworkHealthCard")
    if ($script:root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $healthCardCondition)) {
        throw "Network health must no longer appear on the Tools landing page."
    }
    Invoke-Control "Speed test"
    $null = Find-Control "Start Cloudflare speed test" ([System.Windows.Automation.ControlType]::Button)
    Select-Page Network
    Assert-CompactHealthSummary
    if ((Find-ById "NetworkHealthSummaryDetail").Current.Name -ne "Turn on monitoring or run diagnostics to check your connection.") {
        throw "The Network summary must explain that monitoring is off without showing diagnostics."
    }
    $summaryState = (Find-Control "Monitoring off" ([System.Windows.Automation.ControlType]::Text)).Current.BoundingRectangle
    $publicLabel = (Find-Control "Public IP address" ([System.Windows.Automation.ControlType]::Text)).Current.BoundingRectangle
    $openHealth = (Find-Control "Open network health" ([System.Windows.Automation.ControlType]::Hyperlink)).Current.BoundingRectangle
    if ($summaryState.Bottom -ge $publicLabel.Top -or $openHealth.Bottom -ge $publicLabel.Top) {
        throw "The Network health summary must lead the Network page, above the connection details."
    }
    Invoke-Control "Open network health" ([System.Windows.Automation.ControlType]::Hyperlink)
    $summaryRun = Find-Control "Run network diagnostics" ([System.Windows.Automation.ControlType]::Button)
    $null = Wait-UiRegressionState -Description "Network summary opens Network health with keyboard focus" -Condition { $summaryRun.Current.HasKeyboardFocus }
    if (-not (Find-Control "Health" ([System.Windows.Automation.ControlType]::ListItem)).
        GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected) {
        throw "Open network health must open the single Network health destination, selected under Network."
    }
    Invoke-Control "Back to Network"
    $null = Find-Control "Public IP address" ([System.Windows.Automation.ControlType]::Text)
    @{ Address = "192.0.2.42"; State = 2; Latency = 3 } |
        ConvertTo-Json | Set-Content -LiteralPath $peerPath
    foreach ($mode in @("Light", "Dark")) {
        Select-Page Settings
        Set-UiReviewAppearanceChoice -Root $script:root -Picker ModePicker -Choice $mode
        Select-Page Network
        Select-Page "Health"
        Show-Controls @("Selected peer")
        Invoke-Control "Run network diagnostics"
        $null = Find-Control "Selected LAN peer: 192.0.2.42; Responded - 3 ms" ([System.Windows.Automation.ControlType]::Text)
        if ($ScreenshotDirectory) {
            Save-UiReviewWindowScreenshot $process.MainWindowHandle (Join-Path $ScreenshotDirectory "network-health-peer-$mode.png")
        }
        Open-ServiceStatusFromNetwork
        Test-ServiceStatusTextContrast $mode
        if ($ScreenshotDirectory) {
            Save-UiReviewWindowScreenshot $process.MainWindowHandle (Join-Path $ScreenshotDirectory "service-status-$mode.png")
        }
        Invoke-Control "Back to Network"
    }
    # Service status now returns to Network; the following checks measure the Network health diagram after the same
    # diagnostics run the enlarged-text check uses, so both peer measurements compare the same state.
    Select-Page "Health"
    Show-Controls @("Selected peer")
    Invoke-Control "Run network diagnostics"
    $null = Find-Control "Selected LAN peer: 192.0.2.42; Responded - 3 ms" ([System.Windows.Automation.ControlType]::Text)
    if ($env:GITHUB_ACTIONS -eq "true") {
        if (-not ("SidebarReviewKeyboard" -as [type])) {
            . (Join-Path $PSScriptRoot "UiRegression\Sidebar.Controls.Helpers.ps1")
        }
        $settings = [Windows.UI.ViewManagement.UISettings, Windows.UI.ViewManagement, ContentType = WindowsRuntime]::new()
        $normalPeerHeight = (Show-Address LanPeer).Current.BoundingRectangle.Height
        $originalScale = $settings.TextScaleFactor
        $contrast = [SidebarReviewKeyboard]::GetHighContrastFlags()
        $key = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey('Software\Microsoft\Accessibility')
        $originalValue = $key.GetValue('TextScaleFactor', $null)
        $originalKind = if ($null -ne $originalValue) { $key.GetValueKind('TextScaleFactor') } else { $null }
        $failed = $true
        try {
            Stop-ReviewProcess
            [SidebarReviewKeyboard]::SetHighContrastFlags($contrast -bor 1)
            $key.SetValue('TextScaleFactor', 200, [Microsoft.Win32.RegistryValueKind]::DWord)
            [SidebarReviewKeyboard]::NotifyTextScaleChanged()
            $null = Wait-UiRegressionState -Description "200 percent Network health text" -Condition {
                [Math]::Abs($settings.TextScaleFactor - 2) -lt 0.01
            }
            Start-ReviewProcess
            Select-Page Network
            Select-Page "Health"
            $null = Find-Control "Monitoring off" ([System.Windows.Automation.ControlType]::Text)
            Show-Controls @("Selected peer")
            Invoke-Control "Run network diagnostics"
            $null = Find-Control "Selected LAN peer: 192.0.2.42; Responded - 3 ms" ([System.Windows.Automation.ControlType]::Text)
            $scaled = (Show-Address LanPeer).Current.BoundingRectangle
            $gateway = (Find-Address Gateway).Current.BoundingRectangle
            if ($scaled.Height -lt $normalPeerHeight * 1.6 -or $scaled.Bottom -ge $gateway.Top) {
                throw "The selected peer must honor enlarged text without overlapping the router."
            }
            $window = Get-UiReviewWindowBounds $process.MainWindowHandle
            $null = [UiReviewNativeWindow]::SetWindowPos(
                $process.MainWindowHandle, [IntPtr]::Zero, $window.X, $window.Y, 640, 720, 0x0044)
            Start-Sleep -Milliseconds 400
            Assert-MonitorIndicatorContained
            $diagramScroll = Scroll-Control "DiagramScroll"
            $diagramScroll.SetScrollPercent(35, -1)
            Show-Controls @("Selected peer", "Selected LAN peer: 192.0.2.42; Responded - 3 ms")
            $viewport = $script:root.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
                [System.Windows.Automation.PropertyCondition]::new(
                    [System.Windows.Automation.AutomationElement]::AutomationIdProperty, "DiagramScroll"))
            if (-not (Test-UiRegressionElementWithin -Element (Find-Address LanPeer) -Viewport $viewport -Window $script:root)) {
                throw "The enlarged peer address must be fully reachable in the narrow diagram viewport."
            }
            if ($ScreenshotDirectory) {
                Save-UiReviewWindowScreenshot $process.MainWindowHandle (Join-Path $ScreenshotDirectory "network-health-peer-text-200-high-contrast.png")
            }
            Open-ServiceStatusFromNetwork -ViaBack
            $null = Find-Control "Refresh provider reports" ([System.Windows.Automation.ControlType]::Button)
            foreach ($text in @("Outlook.com", "Degraded service", "Feed unavailable")) {
                $null = Find-Control $text ([System.Windows.Automation.ControlType]::Text)
            }
            if ($ScreenshotDirectory) {
                Save-UiReviewWindowScreenshot $process.MainWindowHandle (Join-Path $ScreenshotDirectory "service-status-text-200-high-contrast.png")
            }
            $failed = $false
        }
        catch {
            $primary = $_
            if ($ScreenshotDirectory -and $process -and -not $process.HasExited) {
                try {
                    Save-UiReviewWindowScreenshot $process.MainWindowHandle (Join-Path $ScreenshotDirectory "network-health-peer-accessibility-failure.png")
                }
                catch { Write-Warning "Peer accessibility failure screenshot also failed: $_" }
            }
            throw $primary
        }
        finally {
            Invoke-UiRegressionCleanup -PrimaryFailed $failed -Steps @(
                { Stop-ReviewProcess },
                {
                    if ($null -eq $originalValue) { $key.DeleteValue('TextScaleFactor', $false) }
                    else { $key.SetValue('TextScaleFactor', $originalValue, $originalKind) }
                    [SidebarReviewKeyboard]::NotifyTextScaleChanged()
                    [SidebarReviewKeyboard]::SetHighContrastFlags($contrast)
                    $null = Wait-UiRegressionState -Description "restored Network health text scale" -Condition {
                        [Math]::Abs($settings.TextScaleFactor - $originalScale) -lt 0.01
                    }
                },
                { $key.Dispose() })
        }
    }
    $monitorPath = Join-Path $peerDirectory "network-monitor.json"
    '{"isEnabled":true}' | Set-Content -LiteralPath $monitorPath
    $monitorEnvironment = @{}
    foreach ($name in @("FINGVIBE_UI_REVIEW_NETWORK_MONITOR", "FINGVIBE_UI_REVIEW_NETWORK_MONITOR_TIME_SCALE", "FINGVIBE_UI_REVIEW_NETWORK_MONITOR_FIXTURE")) {
        $monitorEnvironment[$name] = [Environment]::GetEnvironmentVariable($name)
    }
    try {
        # A 20x monitor clock checks every 3 seconds; the fixture delivers synthetic raw observations without probes.
        $env:FINGVIBE_UI_REVIEW_NETWORK_MONITOR = $monitorPath
        $env:FINGVIBE_UI_REVIEW_NETWORK_MONITOR_TIME_SCALE = "20"
        $env:FINGVIBE_UI_REVIEW_NETWORK_MONITOR_FIXTURE = "1"
        Stop-ReviewProcess
        Start-ReviewProcess
        $indicator = Find-ById "NetworkMonitorIndicator"
        $null = Wait-UiRegressionState -Description "monitoring dot marks a new check" -Condition {
            $indicator.Current.ItemStatus -like "Check started*"
        }
        $null = Wait-UiRegressionState -Description "monitoring dot announces the learning or healthy verdict" -Condition {
            $indicator.Current.Name -like "Network monitoring: Learning - no problems found. Last raw check: today *" -or
                $indicator.Current.Name -like "Network monitoring: Healthy. Last raw check: today *"
        }
        Select-Page Network
        $null = Wait-UiRegressionState -Description "Network summary briefly explains the learning or healthy verdict" -Condition {
            (Find-ById "NetworkHealthSummaryDetail").Current.Name -in @(
                "No problems found while learning your connection's normal behavior.",
                "No problems found with your connection.")
        }
        Assert-CompactHealthSummary
        if ($ScreenshotDirectory) {
            Save-UiReviewWindowScreenshot $process.MainWindowHandle (Join-Path $ScreenshotDirectory "network-summary-monitoring.png")
        }
        $indicator.SetFocus()
        $null = Wait-UiRegressionState -Description "monitoring dot keyboard focus" -Condition { $indicator.Current.HasKeyboardFocus }
        $indicator.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        $null = Find-Control "Run network diagnostics" ([System.Windows.Automation.ControlType]::Button)
        if (-not (Find-Control "Health" ([System.Windows.Automation.ControlType]::ListItem)).
            GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected) {
            throw "The monitoring dot must open Network health, selected under Network."
        }
        Expand-HealthSection "NetworkHealthMonitoringResults"
        $null = Find-Control "Latest monitoring check" ([System.Windows.Automation.ControlType]::Text)
        $null = Wait-UiRegressionState -Description "Network health shows raw ping and DNS observations" -Condition {
            $result = $script:root.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
                [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::AutomationIdProperty, "NetworkHealthRawResult2"))
            $result -and $result.Current.Name -eq "Google 8.8.8.8: 4/5 ping responses, 15-17 ms"
        }
        $null = Find-Control "Gateway 192.0.2.1: 5/5 ping responses, 2-4 ms" ([System.Windows.Automation.ControlType]::Text)
        $null = Find-Control "Google DNS: Error: Timed out after 2 seconds" ([System.Windows.Automation.ControlType]::Text)
        if ((Find-ById "NetworkHealthState").Current.Name -notin @("Learning - no problems found", "Healthy")) {
            throw "Network health must show the learning or healthy verdict for the healthy fixture."
        }
        Assert-MonitoringChip "Background checks on"
        Show-Controls @("Monitor network health")
        $monitorToggle = (Find-ById "NetworkHealthMonitoringSwitch").GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
        $monitorToggle.Toggle()
        $null = Wait-UiRegressionState -Description "monitoring section switch turns background checks off" -Condition {
            (Find-ById "NetworkHealthMonitoringActivity").Current.Name -eq "Background checks off"
        }
        $monitorToggle.Toggle()
        $null = Wait-UiRegressionState -Description "monitoring section switch resumes background checks" -Condition {
            (Find-ById "NetworkHealthState").Current.Name -in @("Learning - no problems found", "Healthy")
        }
        Expand-HealthSection "NetworkHealthIncidentsSection"
        if ((Find-ById "NetworkIncidentEmpty").Current.Name -notlike "No confirmed incidents are saved.*") {
            throw "Network health must state that no incidents are saved before a problem is confirmed."
        }
        if ($ScreenshotDirectory) {
            Save-UiReviewWindowScreenshot $process.MainWindowHandle (Join-Path $ScreenshotDirectory "network-health-monitoring.png")
        }
        $bounds = Get-UiReviewWindowBounds $process.MainWindowHandle
        $null = [UiReviewNativeWindow]::SetWindowPos($process.MainWindowHandle, [IntPtr]::Zero, $bounds.X, $bounds.Y, 640, 600, 0x0044)
        Start-Sleep -Milliseconds 400
        Assert-MonitorIndicatorContained
        Assert-MonitoringChip "Background checks on"

        # Fixture latencies above the absolute limits: the second consecutive suspicious check (30 s cadence, 1.5 s
        # at 20x) confirms a problem on the dot, Network health and the Network summary.
        $env:FINGVIBE_UI_REVIEW_NETWORK_MONITOR_FIXTURE = "problem"
        Stop-ReviewProcess
        Start-ReviewProcess
        $indicator = Find-ById "NetworkMonitorIndicator"
        $null = Wait-UiRegressionState -Description "monitoring dot announces a possible problem" -TimeoutMilliseconds 15000 -Condition {
            $indicator.Current.Name -like "Network monitoring: Possible problem - verifying.*" -or
                $indicator.Current.Name -like "Network monitoring: Problem confirmed.*"
        }
        $null = Wait-UiRegressionState -Description "monitoring dot announces the confirmed problem" -TimeoutMilliseconds 15000 -Condition {
            $indicator.Current.Name -like "Network monitoring: Problem confirmed. Last raw check: today *"
        }
        Select-Page Network
        $null = Wait-UiRegressionState -Description "Network summary shows the confirmed problem" -Condition {
            (Find-ById "NetworkHealthSummaryState").Current.Name -eq "Problem confirmed" -and
                (Find-ById "NetworkHealthSummaryDetail").Current.Name -eq "A connection problem needs attention; open network health for details."
        }
        Assert-CompactHealthSummary
        $indicator.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        $null = Wait-UiRegressionState -Description "Network health explains the confirmed problem and recovery" -Condition {
            (Find-ById "NetworkHealthState").Current.Name -eq "Problem confirmed" -and
                (Find-ById "NetworkHealthStateDetail").Current.Name -like "*Recovery: 0 of 5 consecutive healthy checks*"
        }
        Assert-MonitoringChip "Background checks on"
        Expand-HealthSection "NetworkHealthIncidentsSection"
        $null = Wait-UiRegressionState -Description "Network health lists the ongoing incident newest first" -Condition {
            (Find-ById "NetworkIncidentStatus0").Current.Name -like "Ongoing incident. *High latency: Cloudflare 1.1.1.1*First observed today *confirmed today *Recovery: 0 of 5 consecutive healthy checks.*"
        }
        if ($script:root.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
                [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::AutomationIdProperty, "NetworkIncidentStatus1"))) {
            throw "Repeated suspicious checks must accumulate in one active incident, not create another."
        }
        $incidentBounds = (Find-ById "NetworkIncidentStatus0").Current.BoundingRectangle
        $windowBounds = Get-UiReviewWindowBounds $process.MainWindowHandle
        if (-not $incidentBounds.IsEmpty -and
            ($incidentBounds.Left -lt $windowBounds.X -or $incidentBounds.Right -gt $windowBounds.X + $windowBounds.Width)) {
            throw "Incident history text must wrap within the window instead of overflowing horizontally."
        }
        # The confirmed incident's single automatic deeper check (synthetic probes in UI review) is saved with it.
        $null = Wait-UiRegressionState -Description "the incident reports its saved deeper diagnostics" -Condition {
            (Find-ById "NetworkIncidentStatus0").Current.Name -like "*Deeper diagnostics: complete."
        }
        (Find-ById "NetworkIncidentStatus0").GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
        $null = Wait-UiRegressionState -Description "selected incident shows its timestamped saved evidence" -Condition {
            (Find-ById "NetworkIncidentEvidenceOutcome").Current.Name -eq "Complete: every check finished within the 45-second limit." -and
                (Find-ById "NetworkIncidentEvidenceContext").Current.Name -like "Saved evidence from *, collected today *. This is history, not current status; viewing it sends no probes."
        }
        if ((Find-ById "NetworkIncidentEvidenceTrace").Current.Name -notlike "Traceroute toward 1.1.1.1: destination reached at hop 3.*" -or
            (Find-ById "NetworkIncidentEvidenceCheck0").Current.Name -notlike "Loopback: 127.0.0.1 | Responded | Synthetic UI-review evidence*") {
            throw "Saved evidence must list its checkpoints and traceroute."
        }
        if ((Find-ById "NetworkHealthState").Current.Name -ne "Problem confirmed") {
            throw "Viewing saved evidence must not replace the current health status."
        }
        $listBounds, $evidenceBounds = Show-IncidentEvidenceLayout
        if ($evidenceBounds.Left -lt $listBounds.Right) {
            throw "On a wide window, saved evidence must sit alongside the incident list."
        }
        $windowBounds = Get-UiReviewWindowBounds $process.MainWindowHandle
        if ($listBounds.Left -lt $windowBounds.X -or $evidenceBounds.Right -gt $windowBounds.X + $windowBounds.Width) {
            throw "Incident history and saved evidence must wrap within the window instead of overflowing horizontally."
        }
        if ($ScreenshotDirectory) {
            Save-UiReviewWindowScreenshot $process.MainWindowHandle (Join-Path $ScreenshotDirectory "network-health-problem.png")
        }
        $bounds = Get-UiReviewWindowBounds $process.MainWindowHandle
        $null = [UiReviewNativeWindow]::SetWindowPos($process.MainWindowHandle, [IntPtr]::Zero, $bounds.X, $bounds.Y, 640, 700, 0x0044)
        $null = Wait-UiRegressionState -Description "narrow saved evidence stacks below the incident list" -Condition {
            $list, $panel = Show-IncidentEvidenceLayout
            $panel.Top -ge $list.Bottom -and $panel.Height -ge $evidenceBounds.Height
        }
        if ((Find-ById "NetworkIncidentStatus0").GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected -ne $true) {
            throw "Narrowing the window must keep the selected incident and its evidence."
        }
        if ($ScreenshotDirectory) {
            Save-UiReviewWindowScreenshot $process.MainWindowHandle (Join-Path $ScreenshotDirectory "network-health-problem-narrow.png")
        }
    }
    finally {
        Stop-ReviewProcess
        foreach ($name in $monitorEnvironment.Keys) { [Environment]::SetEnvironmentVariable($name, $monitorEnvironment[$name]) }
        Remove-Item -LiteralPath $monitorPath -ErrorAction SilentlyContinue
    }
    $peerPhasePassed = $true
    Write-Host "Network health current state, monitoring dot/learning and problem verdicts/raw observations/navigation/containment, Service status ledger/states/details/refresh/narrow/focus, checkpoints, peer outcomes/themes/accessibility, WAN validation, privacy, scrolling, Network summary/Tools navigation, and speed-test entry passed."
}
catch {
    if ($ScreenshotDirectory -and $process -and -not $process.HasExited -and
        [UiReviewNativeWindow]::GetForegroundWindow() -eq $process.MainWindowHandle) {
        $null = New-Item -ItemType Directory -Path $ScreenshotDirectory -Force
        Save-UiReviewWindowScreenshot $process.MainWindowHandle (Join-Path $ScreenshotDirectory "network-health-failure.png")
    }
    throw
}
finally {
    Stop-ReviewProcess
    if ($peerPhase -and $ScreenshotDirectory) {
        Complete-UiRegressionPhase -Phase $peerPhase -Directory $ScreenshotDirectory -Succeeded $peerPhasePassed
    }
    $env:FINGVIBE_UI_REVIEW = $previousReview
    $env:FINGVIBE_UI_REVIEW_PEER = $previousPeer
    Remove-Item -LiteralPath $peerPath
    Remove-Item -LiteralPath $peerDirectory
}
