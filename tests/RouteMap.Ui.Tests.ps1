param(
    [Parameter(Mandatory)][string] $AppPath,
    [Parameter(Mandatory)][string] $ScreenshotDirectory
)

$ErrorActionPreference = 'Stop'
# Route map uses synthetic traces, locations and operators in UI review: no probes and no database download.
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'Route map UI checks require a disposable GitHub-hosted desktop.'
}
. (Join-Path $PSScriptRoot '..\.github\scripts\UiReviewScreenshot.ps1')
. (Join-Path $PSScriptRoot '..\.github\scripts\UiReviewAppearance.ps1')
. (Join-Path $PSScriptRoot 'UiRegression\Helpers.ps1')
if (-not ('SidebarReviewKeyboard' -as [type])) {
    . (Join-Path $PSScriptRoot 'UiRegression\Sidebar.Controls.Helpers.ps1')
}
$dot = [char]0x00B7
$arrow = [char]0x2192

function Find-RouteElement([string] $Property, [string] $Value) {
    if (-not $script:root) { return $null }
    $propertyId = if ($Property -eq 'Name') { [System.Windows.Automation.AutomationElement]::NameProperty }
        else { [System.Windows.Automation.AutomationElement]::AutomationIdProperty }
    $script:root.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.PropertyCondition]::new($propertyId, $Value))
}

function Wait-RouteElement([string] $Property, [string] $Value, [string] $Description) {
    Wait-UiRegressionState { $element = Find-RouteElement $Property $Value; if (Test-UiRegressionElementVisible $element) { $element } } $Description
}

function Invoke-RouteElement($Element) {
    $Element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
}

function Show-RouteTargets([string[]] $Ids, [string] $Description) {
    $null = Show-UiRegressionScrollTargets -GetViewport { Find-RouteElement AutomationId RouteMapScroll } `
        -GetTargets { foreach ($id in $Ids) { Find-RouteElement AutomationId $id } } -GetWindow { $script:root } `
        -Description $Description
}

function Get-RouteText([string] $Id) { (Find-RouteElement AutomationId $Id).Current.Name }

# The destination is an AutoSuggestBox; its inner edit carries the value and keyboard focus.
function Get-RouteDestinationEdit {
    $box = Find-RouteElement AutomationId RouteMapDestinationBox
    if (-not $box) { return $null }
    $box.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::Edit))
}

function Get-RouteSuggestionItems {
    # WinUI exposes the popup twice in the window tree; enumerate a single list.
    $list = Find-RouteElement AutomationId SuggestionsList
    if ($list -and -not $list.Current.IsOffscreen) {
        $list.FindAll([System.Windows.Automation.TreeScope]::Descendants,
            [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                [System.Windows.Automation.ControlType]::ListItem))
    }
}

function Get-RouteSuggestionNames {
    Get-RouteSuggestionItems | ForEach-Object { $_.Current.Name }
}

function Select-RouteSuggestion([string] $Query, [string] $Expected) {
    $edit = Get-RouteDestinationEdit
    $value = $edit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
    $value.SetValue('')
    $edit.SetFocus()
    $null = Wait-UiRegressionState { (Get-RouteDestinationEdit).Current.HasKeyboardFocus } 'destination keyboard focus'
    foreach ($character in $Query.ToUpperInvariant().ToCharArray()) { [SidebarReviewKeyboard]::Tap([int]$character) }
    $null = Wait-UiRegressionState {
        $value.Current.Value -ieq $Query -and @(Get-RouteSuggestionNames)[0] -ceq $Expected
    } "first suggestion '$Expected' for '$Query'"
    $before = Get-RouteRequest
    $status = Get-RouteText RouteMapStatusText
    [SidebarReviewKeyboard]::Tap(0x28)
    [SidebarReviewKeyboard]::Tap(0x0D)
    $hostname = $Expected.Split(',')[0]
    $null = Wait-UiRegressionState { $value.Current.Value -ceq $hostname } "destination filled with $hostname"
    Start-Sleep -Milliseconds 500
    if ((Get-RouteRequest) -ne $before -or (Get-RouteText RouteMapStatusText) -cne $status) {
        throw "Choosing the '$hostname' suggestion must only fill the destination, not start a trace."
    }
}

function Get-RouteHopNames {
    $list = Find-RouteElement AutomationId RouteMapHopList
    $items = $list.FindAll([System.Windows.Automation.TreeScope]::Children,
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::ListItem))
    @($items | ForEach-Object { $_.Current.Name })
}

function Get-RouteRequest {
    (Get-UiRegressionSurfaceState -GetElement { Find-RouteElement AutomationId RouteMapHopList } -Description 'Route map hops').Request
}

function Select-RouteNavigation([string] $Id) {
    $item = Find-RouteElement AutomationId $Id
    if (-not (Test-UiRegressionElementVisible $item)) { Invoke-RouteElement (Find-RouteElement AutomationId TogglePaneButton) }
    (Find-RouteElement AutomationId $Id).GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
}

function Start-RouteApp {
    $script:process = Start-Process -FilePath $AppPath -PassThru
    $null = Wait-UiRegressionState {
        $script:process.Refresh()
        if ($script:process.HasExited) { throw "Route map review app exited: $($script:process.ExitCode)." }
        $script:process.MainWindowHandle -ne [IntPtr]::Zero
    } 'route map review window' -TimeoutMilliseconds 30000
    Initialize-UiReviewWindow $script:process.MainWindowHandle
    $script:root = [System.Windows.Automation.AutomationElement]::FromHandle($script:process.MainWindowHandle)
    $null = Wait-UiRegressionState { Find-RouteElement AutomationId ToolsNavItem } 'Tools navigation readiness'
}

function Stop-RouteApp {
    Stop-UiRegressionApp $script:process
    if ($script:process) { $script:process.Dispose() }
    $script:process = $null
    $script:root = $null
}

function Open-RouteMapPage {
    Select-RouteNavigation ToolsNavItem
    $card = Wait-UiRegressionState { Find-RouteElement AutomationId RouteMapCard } 'Route map Tools card'
    $card.SetFocus()
    $scrollItem = $null
    if ($card.TryGetCurrentPattern([System.Windows.Automation.ScrollItemPattern]::Pattern, [ref]$scrollItem)) { $scrollItem.ScrollIntoView() }
    $null = Wait-UiRegressionState { Test-UiRegressionElementVisible (Find-RouteElement AutomationId RouteMapCard) } 'reachable Route map card'
    Invoke-RouteElement (Find-RouteElement AutomationId RouteMapCard)
    $null = Wait-RouteElement AutomationId RouteMapDestinationBox 'Route map page'
    $null = Wait-RouteElement Name 'Back to Tools' 'Route map Back'
}

function Start-RouteTrace([string] $Destination, [switch] $UseEnter) {
    $before = Get-RouteRequest
    $box = Get-RouteDestinationEdit
    $box.SetFocus()
    $null = Wait-UiRegressionState { (Get-RouteDestinationEdit).Current.HasKeyboardFocus } 'destination keyboard focus'
    # Setting the inner TextBox's ValuePattern bypasses AutoSuggestBox's user-input snapshot.
    # Escape then restores an old value, and Enter can submit an earlier selected suggestion.
    [System.Windows.Forms.SendKeys]::SendWait('^a')
    $keys = $Destination -replace '([+^%~(){}\[\]])', '{$1}'
    [System.Windows.Forms.SendKeys]::SendWait($keys)
    $null = Wait-UiRegressionState {
        (Get-RouteDestinationEdit).GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value -ceq $Destination
    } 'destination edit value'
    # Escape restores AutoSuggestBox's asynchronous input snapshot, which can lag behind the edit.
    # Moving focus commits the exact text without reverting its final keystrokes.
    (Find-RouteElement AutomationId RouteMapTraceButton).SetFocus()
    $null = Wait-UiRegressionState {
        @(Get-RouteSuggestionItems).Count -eq 0 -and
            (Get-RouteDestinationEdit).GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value -ceq $Destination
    } 'dismissed destination suggestions with the requested text retained'
    if ($UseEnter) {
        (Get-RouteDestinationEdit).SetFocus()
        $null = Wait-UiRegressionState { (Get-RouteDestinationEdit).Current.HasKeyboardFocus } 'destination keyboard focus for Enter'
        [SidebarReviewKeyboard]::Tap(0x0D)
    }
    else {
        Invoke-RouteElement (Find-RouteElement AutomationId RouteMapTraceButton)
    }
    return $before
}

function Wait-RouteResult([int] $After, [string] $Destination, [string] $Status) {
    $null = Wait-UiRegressionSurfaceState -GetElement { Find-RouteElement AutomationId RouteMapHopList } `
        -Description 'Route map hops' -State Ready -Selection $Destination -After $After
    $actual = Get-RouteText RouteMapRouteStatus
    if ($actual -cne $Status) { throw "Route status must be '$Status', got '$actual'." }
}

function Assert-RouteHop([int] $Number, [string] $Pattern) {
    $name = @(Get-RouteHopNames) | Where-Object { $_ -like "Hop $Number, *" } | Select-Object -First 1
    if ($name -notlike $Pattern) { throw "Hop $Number must match '$Pattern', got '$name'." }
}

function Wait-RouteText([string] $Id, [string] $Expected) {
    $null = Wait-UiRegressionState { $element = Find-RouteElement AutomationId $Id; $element -and $element.Current.Name -ceq $Expected } "$Id '$Expected'"
    Show-RouteTargets @($Id) "Route map '$Id'"
}

function Assert-RouteZoomLimit([string] $Description) {
    Show-RouteTargets @('RouteMapZoomInButton', 'RouteMapFitButton') "$Description zoom controls"
    $zoomIn = Find-RouteElement AutomationId RouteMapZoomInButton
    for ($step = 0; $step -lt 30 -and $zoomIn.Current.IsEnabled; $step++) {
        Invoke-RouteElement $zoomIn
        Start-Sleep -Milliseconds 50
        $zoomIn = Find-RouteElement AutomationId RouteMapZoomInButton
    }
    $null = Wait-UiRegressionState { -not (Find-RouteElement AutomationId RouteMapZoomInButton).Current.IsEnabled } "$Description zoom-in limit"
    $null = Wait-RouteElement AutomationId RouteMapClosestZoomText "$Description closest zoom notice"
    $scale = Get-RouteText RouteMapScaleText
    if ($scale -notmatch 'about (9\d\d|1,0\d\d) km across') { throw "$Description must stop at about 1,000 km across: '$scale'." }
}

function Save-RouteScreenshot([string] $Name) {
    Save-UiReviewWindowScreenshot $script:process.MainWindowHandle (Join-Path $ScreenshotDirectory "route-map-$Name.png")
}

$environment = Save-UiRegressionEnvironment @('FINGVIBE_UI_REVIEW', 'FINGVIBE_UI_REVIEW_INVENTORY', 'FINGVIBE_UI_REVIEW_SNAPSHOT',
    'FINGVIBE_UI_REVIEW_ROUTE_MAP_DELAY', 'FINGVIBE_UI_REVIEW_SCAN_HOLD', 'FINGVIBE_UI_REVIEW_CURRENT_SNAPSHOT')
$fixture = Join-Path ([IO.Path]::GetTempPath()) "fingvibe-route-map-ui-$([Guid]::NewGuid().ToString('N'))"
$scanHold = Join-Path $fixture 'scan.hold'
$contrast = [SidebarReviewKeyboard]::GetHighContrastFlags()
$script:process = $null
$script:root = $null
$phase = $null
$failure = $null
try {
    $null = New-Item -ItemType Directory -Path $fixture
    $null = New-Item -ItemType Directory -Path $ScreenshotDirectory -Force
    $env:FINGVIBE_UI_REVIEW = '1'
    $env:FINGVIBE_UI_REVIEW_INVENTORY = Join-Path $fixture 'device-inventory.json'
    $env:FINGVIBE_UI_REVIEW_SNAPSHOT = Join-Path $fixture 'unused-snapshot.json'
    $env:FINGVIBE_UI_REVIEW_CURRENT_SNAPSHOT = '0'
    $env:FINGVIBE_UI_REVIEW_SCAN_HOLD = $scanHold
    # Slow enough to cancel mid-trace, fast enough for the job budget (an unreached trace sends 90 scripted probes).
    $env:FINGVIBE_UI_REVIEW_ROUTE_MAP_DELAY = '40'
    [SidebarReviewKeyboard]::SetHighContrastFlags($contrast -band (-bnot [uint32]1))

    $phase = Step-UiRegressionPhase $phase 'RouteMap/input' -Directory $ScreenshotDirectory
    Start-RouteApp
    Open-RouteMapPage
    foreach ($id in @('RouteMapDatabaseText', 'RouteMapAttributionLink', 'RouteMapAttributionText')) {
        Show-RouteTargets @($id) "Route map '$id'"
    }
    if ((Find-RouteElement AutomationId RouteMapAttributionLink).Current.Name -cne 'IP Geolocation by DB-IP (opens in browser)') {
        throw 'The DB-IP attribution link must name its browser destination.'
    }
    if ((Get-RouteText RouteMapDatabaseText) -notlike '*No probes are sent and no database is downloaded*') {
        throw 'UI review must explain that it uses synthetic data without downloads.'
    }
    $before = Start-RouteTrace 'https://www.example.com/path'
    $null = Wait-RouteElement AutomationId RouteMapInputError 'invalid destination explanation'
    if ((Get-RouteText RouteMapInputError) -cne 'Enter only the hostname, without http:// or a path.') {
        throw "Invalid input must be explained, got '$(Get-RouteText RouteMapInputError)'."
    }
    if ((Get-RouteRequest) -ne $before) { throw 'Invalid input must not start a trace.' }

    $phase = Step-UiRegressionPhase $phase 'RouteMap/suggestions' -Directory $ScreenshotDirectory
    $spain = 'www.rediris.es, RedIRIS research and education network, Madrid, Spain'
    $edit = Get-RouteDestinationEdit
    $edit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('')
    $edit.SetFocus()
    foreach ($character in 'SPAIN'.ToCharArray()) { [SidebarReviewKeyboard]::Tap([int]$character) }
    $null = Wait-UiRegressionState { @(Get-RouteSuggestionNames | Where-Object { $_ -like '*, Spain' }).Count -eq 5 } 'five Spain suggestions'
    if ((Get-RouteSuggestionNames)[0] -cne $spain) { throw "Spain suggestions must start with RedIRIS, got '$((Get-RouteSuggestionNames)[0])'." }
    if (-not (Find-RouteElement Name "Representative destinations $dot located in Spain")) { throw 'The Spain group must be labelled.' }
    Save-RouteScreenshot 'suggestions'
    [SidebarReviewKeyboard]::Tap(0x1B)
    Select-RouteSuggestion 'complutense' 'www.ucm.es, Complutense University of Madrid, Madrid, Spain'
    Select-RouteSuggestion 'apple' ('www.apple.com, Apple, number 1 of the world' + "'" + 's largest companies, market value 5.2 trillion US dollars on 14 November 2026')

    $phase = Step-UiRegressionPhase $phase 'RouteMap/multi-country' -Directory $ScreenshotDirectory
    $before = Start-RouteTrace 'www.rediris.es' -UseEnter
    Wait-RouteResult $before 'www.rediris.es' "Reached $dot 18 hops $dot 40 ms"
    if ((Get-RouteText RouteMapTitle) -cne "Prague $arrow www.rediris.es") { throw "Unexpected route title '$(Get-RouteText RouteMapTitle)'." }
    if ((Get-RouteText RouteMapTracedAddress) -notlike '*130.206.13.20, resolved once from www.rediris.es*') {
        throw 'The header must show the exact traced IPv4 address.'
    }
    $hops = @(Get-RouteHopNames)
    if ($hops.Count -ne 18) { throw "The hop list must show all 18 measured hops, got $($hops.Count)." }
    if ((Get-RouteText RouteMapHopSummary) -cne "18 measured $dot 16 replied") { throw 'The summary must count responding hops, not probes.' }
    Assert-RouteHop 1 'Hop 1, 192.168.1.1, private, round trip 4*'
    Assert-RouteHop 2 'Hop 2, 100.64.0.1, shared CGNAT*'
    Assert-RouteHop 6 'Hop 6, 62.115.32.254, Newark, excluded, location is suspicious: needs at least 43 ms*'
    Assert-RouteHop 7 'Hop 7, no response, 3 of 3 probes timed out'
    Assert-RouteHop 15 'Hop 15, 149.14.241.18, Madrid, round trip 40 ms, 1 of 3 probes timed out'
    Wait-RouteText RouteMapSuspiciousTitle '1 suspicious location excluded from the map'
    if ((Get-RouteText RouteMapSilentHopsNote) -notlike 'Hops 7, 17 did not answer; later hops and the destination did.*') {
        throw 'Unanswered hops followed by replies must be explained.'
    }
    $mapStatus = (Find-RouteElement AutomationId RouteMapCanvas).Current.ItemStatus
    if ($mapStatus -notlike '*1 suspicious location is excluded.*') { throw "Map status must report the exclusion: '$mapStatus'." }
    Show-RouteTargets @('RouteMapCanvas') 'route map'
    Save-RouteScreenshot 'multi-country-dark'

    $phase = Step-UiRegressionPhase $phase 'RouteMap/switches' -Directory $ScreenshotDirectory
    $request = Get-RouteRequest
    $exclude = Find-RouteElement AutomationId RouteMapExcludeSwitch
    $exclude.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
    Wait-RouteText RouteMapSuspiciousTitle '1 suspicious location shown with amber dashed links'
    Assert-RouteHop 6 'Hop 6, 62.115.32.254, Newark, suspicious, *'
    if ((Find-RouteElement AutomationId RouteMapCanvas).Current.ItemStatus -like '*excluded*') { throw 'Shown suspicious hops are not excluded.' }
    Save-RouteScreenshot 'suspicious-shown'
    $exclude.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
    $null = Wait-UiRegressionState { (Get-RouteText RouteMapSuspiciousTitle) -ceq '1 suspicious location excluded from the map' } 'suspicious hops excluded again'
    Show-RouteTargets @('RouteMapOptionsButton') 'Map options'
    Invoke-RouteElement (Find-RouteElement AutomationId RouteMapOptionsButton)
    $smooth = Wait-RouteElement AutomationId RouteMapSmoothSwitch 'Smooth corners option'
    $smooth.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
    $null = Wait-UiRegressionState { (Find-RouteElement AutomationId RouteMapCanvas).Current.ItemStatus -like '* Straight links.' } 'straight links rendered'
    # The status proves the redraw; let composition present it before the evidence capture.
    Start-Sleep -Milliseconds 500
    Save-RouteScreenshot 'straight-links'
    $smooth.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
    if ((Get-RouteRequest) -ne $request) { throw 'Map switches must not trace again.' }
    [SidebarReviewKeyboard]::Tap(0x1B)

    $phase = Step-UiRegressionPhase $phase 'RouteMap/zoom-keyboard' -Directory $ScreenshotDirectory
    Assert-RouteZoomLimit 'Pointer'
    $canvas = Find-RouteElement AutomationId RouteMapCanvas
    $canvas.SetFocus()
    $null = Wait-UiRegressionState { (Find-RouteElement AutomationId RouteMapCanvas).Current.HasKeyboardFocus } 'map keyboard focus'
    [SidebarReviewKeyboard]::Tap(0x24)
    $null = Wait-UiRegressionState { (Find-RouteElement AutomationId RouteMapZoomInButton).Current.IsEnabled } 'Home fits the wide route'
    for ($step = 0; $step -lt 30 -and (Find-RouteElement AutomationId RouteMapZoomInButton).Current.IsEnabled; $step++) {
        [SidebarReviewKeyboard]::Tap(0x6B)
        Start-Sleep -Milliseconds 50
    }
    Show-RouteTargets @('RouteMapZoomInButton', 'RouteMapFitButton') 'keyboard zoom controls'
    $null = Wait-RouteElement AutomationId RouteMapClosestZoomText 'keyboard closest zoom'
    foreach ($key in @(0x25, 0x26, 0x27, 0x28)) { [SidebarReviewKeyboard]::Tap($key) }
    Invoke-RouteElement (Find-RouteElement AutomationId RouteMapFitButton)
    $null = Wait-UiRegressionState { (Find-RouteElement AutomationId RouteMapZoomInButton).Current.IsEnabled } 'Fit route'

    $phase = Step-UiRegressionPhase $phase 'RouteMap/cdn' -Directory $ScreenshotDirectory
    Select-RouteSuggestion 'amazon' ('www.amazon.com, Amazon, number 3 of the world' + "'" + 's largest companies, market value 2.9 trillion US dollars on 14 November 2026')
    $before = Get-RouteRequest
    Invoke-RouteElement (Find-RouteElement AutomationId RouteMapTraceButton)
    Wait-RouteResult $before 'www.amazon.com' "Reached $dot 10 hops $dot 2 ms"
    if ((Get-RouteText RouteMapTitle) -cne "Prague $arrow www.amazon.com") { throw 'The CDN route must start in Prague.' }
    Assert-RouteHop 10 'Hop 10, 13.227.224.215, Prague, content delivery network, Amazon CloudFront, *'
    Assert-RouteHop 3 'Hop 3, 185.8.164.3, St*kov, round trip*'
    Wait-RouteText RouteMapCdnNoteText ('www.amazon.com answered from Amazon CloudFront, a content delivery network (CDN), 2 ms away in Prague. ' +
        "CDNs keep copies of large websites close to visitors, so this route ends at the nearest copy, not at the site's own servers.")
    $null = Wait-UiRegressionState { -not (Find-RouteElement AutomationId RouteMapZoomInButton).Current.IsEnabled } 'single-city fit at the closest zoom'
    Show-RouteTargets @('RouteMapZoomInButton', 'RouteMapFitButton') 'single-city zoom controls'
    $null = Wait-RouteElement AutomationId RouteMapClosestZoomText 'single-city closest zoom notice'
    Show-RouteTargets @('RouteMapCanvas') 'CDN map'
    Save-RouteScreenshot 'cdn'

    $phase = Step-UiRegressionPhase $phase 'RouteMap/cancel-unreached' -Directory $ScreenshotDirectory
    $before = Start-RouteTrace 'unreachable.example.net'
    $null = Wait-UiRegressionSurfaceState -GetElement { Find-RouteElement AutomationId RouteMapHopList } -Description 'Route map hops' `
        -State Loading -Selection 'unreachable.example.net' -After $before
    $null = Wait-UiRegressionState { @(Get-RouteHopNames).Count -ge 2 } 'hops measured before cancellation'
    $cancel = Find-RouteElement AutomationId RouteMapTraceButton
    if ($cancel.Current.Name -cne 'Cancel trace') { throw 'The trace action must change to Cancel trace.' }
    if (-not $cancel.Current.IsEnabled -or -not $cancel.Current.IsKeyboardFocusable) { throw 'Cancel must be enabled and keyboard reachable while tracing.' }
    Invoke-RouteElement $cancel
    $null = Wait-UiRegressionState { (Find-RouteElement AutomationId RouteMapHopList).Current.ItemStatus -eq 'Idle' } 'cancelled trace'
    $null = Wait-UiRegressionState { (Get-RouteText RouteMapStatusText) -eq 'Trace cancelled. Hops measured so far are shown.' } 'cancel status'
    if ((Get-RouteText RouteMapRouteStatus) -notlike "Cancelled $dot * hops measured") { throw 'A cancelled trace must keep its measured hops.' }
    if (-not (Find-RouteElement AutomationId RouteMapTraceButton).Current.IsEnabled) { throw 'Trace must be available again after cancellation.' }
    $before = Start-RouteTrace 'unreachable.example.net'
    Wait-RouteResult $before 'unreachable.example.net' "Not reached $dot 30 hops"
    if ((Find-RouteElement AutomationId RouteMapTraceButton).Current.Name -cne 'Trace again') { throw 'The same destination offers Trace again.' }
    Assert-RouteHop 5 'Hop 5, 195.66.224.31, London, *'
    if (Find-RouteElement AutomationId RouteMapSilentHopsNote) { throw 'Trailing unanswered hops are not followed by replies.' }
    Save-RouteScreenshot 'unreached'

    $phase = Step-UiRegressionPhase $phase 'RouteMap/busy-lease' -Directory $ScreenshotDirectory
    Set-Content -LiteralPath $scanHold -Value 'hold'
    Select-RouteNavigation DevicesNavItem
    Invoke-RouteElement (Wait-UiRegressionState { $scan = Find-RouteElement AutomationId ScanButton; if ($scan -and $scan.Current.IsEnabled) { $scan } } 'Scan LAN ready')
    $null = Wait-RouteElement Name 'Cancel scan' 'held LAN scan'
    Open-RouteMapPage
    $before = Start-RouteTrace 'www.rediris.es'
    $null = Wait-UiRegressionState { (Get-RouteText RouteMapStatusText) -eq 'A LAN scan is in progress. Wait for it to finish, then trace again.' } 'busy explanation'
    Start-Sleep -Milliseconds 500
    $state = Get-UiRegressionSurfaceState -GetElement { Find-RouteElement AutomationId RouteMapHopList } -Description 'Route map hops'
    if ($state.Request -ne $before -or $state.State -eq 'Loading') {
        throw 'A busy trace request must be rejected, not queued.'
    }
    Remove-Item -LiteralPath $scanHold
    $null = Wait-UiRegressionState { -not (Test-UiRegressionElementVisible (Find-RouteElement Name 'Cancel scan')) } 'released LAN scan' -TimeoutMilliseconds 30000

    $phase = Step-UiRegressionPhase $phase 'RouteMap/narrow' -Directory $ScreenshotDirectory
    $null = [UiReviewNativeWindow]::SetWindowPos($script:process.MainWindowHandle, [IntPtr]::Zero, 0, 0, 640, 760, 0x0044)
    $before = Start-RouteTrace 'www.rediris.es'
    Wait-RouteResult $before 'www.rediris.es' "Reached $dot 18 hops $dot 40 ms"
    $null = Wait-UiRegressionState {
        $map = (Find-RouteElement AutomationId RouteMapCanvas).Current.BoundingRectangle
        $list = (Find-RouteElement AutomationId RouteMapHopList).Current.BoundingRectangle
        $list.Top -gt $map.Bottom
    } 'hops stacked below the map'
    foreach ($id in @('RouteMapTraceButton', 'RouteMapExcludeSwitch', 'RouteMapFitButton', 'RouteMapHopList')) {
        Show-RouteTargets @($id) "narrow '$id'"
        if (-not (Test-UiRegressionElementWithin (Find-RouteElement AutomationId $id) (Find-RouteElement AutomationId RouteMapScroll) $script:root)) {
            throw "'$id' must stay inside the narrow Route map page without horizontal scrolling."
        }
    }
    Save-RouteScreenshot 'narrow'

    $phase = Step-UiRegressionPhase $phase 'RouteMap/high-contrast' -Directory $ScreenshotDirectory
    Stop-RouteApp
    [SidebarReviewKeyboard]::SetHighContrastFlags($contrast -bor 1)
    Start-RouteApp
    Open-RouteMapPage
    $before = Start-RouteTrace 'www.rediris.es'
    Wait-RouteResult $before 'www.rediris.es' "Reached $dot 18 hops $dot 40 ms"
    Show-RouteTargets @('RouteMapCanvas') 'high-contrast map'
    Save-RouteScreenshot 'high-contrast'
}
catch {
    $failure = $_
    Write-Host $failure
    Write-Host $failure.ScriptStackTrace
    if ($script:process -and -not $script:process.HasExited) {
        try {
            $windows = [System.Windows.Automation.AutomationElement]::RootElement.FindAll([System.Windows.Automation.TreeScope]::Children,
                [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $script:process.Id))
            foreach ($window in $windows) {
                Write-Host "Route window: $($window.Current.ClassName)"
                foreach ($node in $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)) {
                    if ($node.Current.ControlType.ProgrammaticName -match 'List|Edit' -or $node.Current.Name -match 'Spain|RedIRIS') {
                        Write-Host "$($node.Current.ControlType.ProgrammaticName) '$($node.Current.AutomationId)' '$($node.Current.Name)'"
                    }
                }
            }
        } catch { Write-Warning "Could not capture Route map automation tree: $_" }
        try { Save-RouteScreenshot 'failure' }
        catch { Write-Warning "Could not capture Route map failure: $_" }
    }
    throw $failure
}
finally {
    Invoke-UiRegressionCleanup -PrimaryFailed ($null -ne $failure) -Steps @(
        { if ($phase) { Complete-UiRegressionPhase -Phase $phase -Directory $ScreenshotDirectory -Succeeded ($null -eq $failure) } },
        { if (Test-Path -LiteralPath $scanHold) { Remove-Item -LiteralPath $scanHold } },
        { Stop-RouteApp },
        { [SidebarReviewKeyboard]::SetHighContrastFlags($contrast) },
        { Restore-UiRegressionEnvironment $environment },
        { if (Test-Path -LiteralPath $fixture) { Remove-Item -LiteralPath $fixture -Recurse -Force } }
    )
}
