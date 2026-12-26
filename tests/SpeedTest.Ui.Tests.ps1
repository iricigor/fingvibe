param(
    [Parameter(Mandatory)][string] $AppPath,
    [Parameter(Mandatory)][string] $ScreenshotDirectory
)

$ErrorActionPreference = 'Stop'
# #776: the fixed header stays above a gauge-first body: provider and actions, the larger Download card beside the
# compact Upload and latency column, then collapsed History and About expanders.
$speedDocument = [System.Xml.XmlDocument]::new()
$speedDocument.Load((Join-Path $PSScriptRoot '..\src\FingVibe.App\Tools\SpeedTestPage.xaml'))
$xamlNamespace = 'http://schemas.microsoft.com/winfx/2006/xaml'
$speedScroll = $speedDocument.SelectSingleNode("//*[local-name()='ScrollViewer']")
$pageChildren = @($speedScroll.SelectNodes("./*[local-name()='StackPanel']/*"))
$sectionNames = @($pageChildren | ForEach-Object { $_.GetAttribute('Name', $xamlNamespace) })
if (-not $speedScroll -or $speedScroll.PreviousSibling.LocalName -ne 'Grid' -or
    -not $speedScroll.PreviousSibling.SelectSingleNode(".//*[local-name()='PageBackButton' and @Destination='Tools']") -or
    ($sectionNames -join ',') -ne 'ProviderRow,LiveGauges,SpeedHistoryExpander,AboutTestExpander') {
    throw 'The Speed test page must keep its header fixed above the provider row, gauges, History and About expanders, in order, with no loose paragraphs.'
}
foreach ($membership in @(
    @{ Section = 'ProviderRow'; Names = @('ProviderText', 'StartTestButton', 'CancelTestButton') },
    @{ Section = 'DownloadCard'; Names = @('DownloadGauge', 'StatusText', 'TestProgress') },
    @{ Section = 'UploadColumn'; Names = @('UploadGauge', 'LatencyResultText', 'LocationResultText') },
    @{ Section = 'AboutTestExpander'; Names = @('DownloadScaleText', 'UploadScaleText') },
    @{ Section = 'SpeedHistoryExpander'; Names = @('SpeedHistoryMessage', 'SpeedHistoryResults') })) {
    $section = $speedDocument.SelectSingleNode("//*[@*[local-name()='Name']='$($membership.Section)']")
    foreach ($name in $membership.Names) {
        if (-not $section -or -not $section.SelectSingleNode(".//*[@*[local-name()='Name']='$name']")) {
            throw "$name must belong to the Speed test $($membership.Section)."
        }
    }
}
$downloadGauge = $speedDocument.SelectSingleNode("//*[@*[local-name()='Name']='DownloadGauge']")
$uploadGauge = $speedDocument.SelectSingleNode("//*[@*[local-name()='Name']='UploadGauge']")
$about = $speedDocument.SelectSingleNode("//*[@*[local-name()='Name']='AboutTestExpander']")
if ($downloadGauge.GetAttribute('IsPrimary') -cne 'True' -or $uploadGauge.HasAttribute('IsPrimary') -or
    $about.LocalName -cne 'Expander' -or $about.GetAttribute('IsExpanded') -eq 'True') {
    throw 'Download must be the primary gauge, Upload the compact one, and About this test must start collapsed.'
}
$pageCode = Get-Content (Join-Path $PSScriptRoot '..\src\FingVibe.App\Tools\SpeedTestPage.xaml.cs') -Raw
$resultCode = [regex]::Match($pageCode, '(?s)case "result":.*?break;').Value
if ($resultCode -match 'ResetGauges' -or $pageCode -notmatch 'DownloadGauge\.ShowResult' -or
    $pageCode -notmatch 'UploadGauge\.ShowResult' -or
    $pageCode -notmatch '(?s)private void SetRunning\(.*?if \(cancelling\)\s*\{\s*ResetGauges\(\);') {
    throw 'Completion must keep the gauges at their final values; only cancellation and failures clear them.'
}

if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'Speed test UI checks require a disposable GitHub-hosted desktop.'
}
. (Join-Path $PSScriptRoot '..\.github\scripts\UiReviewScreenshot.ps1')
. (Join-Path $PSScriptRoot '..\.github\scripts\UiReviewAppearance.ps1')
. (Join-Path $PSScriptRoot 'UiRegression\Helpers.ps1')
if (-not ('SidebarReviewKeyboard' -as [type])) {
    . (Join-Path $PSScriptRoot 'UiRegression\Sidebar.Controls.Helpers.ps1')
}

function Find-SpeedElement([string] $Property, [string] $Value) {
    if (-not $script:root) { return $null }
    $propertyId = if ($Property -eq 'Name') { [System.Windows.Automation.AutomationElement]::NameProperty }
        else { [System.Windows.Automation.AutomationElement]::AutomationIdProperty }
    $script:root.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.PropertyCondition]::new($propertyId, $Value))
}

function Wait-SpeedElement([string] $Property, [string] $Value, [string] $Description) {
    Wait-UiRegressionState { Find-SpeedElement $Property $Value } $Description
}

function Invoke-SpeedElement($Element) {
    $Element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
}

function Show-SpeedTargets([string[]] $Names, [string] $Description) {
    $null = Show-UiRegressionScrollTargets -GetViewport { Find-SpeedElement AutomationId SpeedTestScroll } `
        -GetTargets { foreach ($name in $Names) { Find-SpeedElement Name $name } } -GetWindow { $script:root } `
        -Description $Description
}

function Wait-SpeedStatus([string] $Expected) {
    $null = Wait-UiRegressionState { (Find-SpeedElement AutomationId StatusText).Current.Name -eq $Expected } "status '$Expected'"
}

function Select-SpeedNavigation([string] $Id) {
    $item = Find-SpeedElement AutomationId $Id
    if (-not (Test-UiRegressionElementVisible $item)) { Invoke-SpeedElement (Find-SpeedElement AutomationId TogglePaneButton) }
    (Find-SpeedElement AutomationId $Id).GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
}

function Start-SpeedApp {
    $script:process = Start-Process -FilePath $AppPath -PassThru
    $null = Wait-UiRegressionState {
        $script:process.Refresh()
        if ($script:process.HasExited) { throw "Speed test review app exited: $($script:process.ExitCode)." }
        $script:process.MainWindowHandle -ne [IntPtr]::Zero
    } 'speed test review window' -TimeoutMilliseconds 30000
    Initialize-UiReviewWindow $script:process.MainWindowHandle
    $script:root = [System.Windows.Automation.AutomationElement]::FromHandle($script:process.MainWindowHandle)
    $null = Wait-SpeedElement AutomationId ToolsNavItem 'Tools navigation readiness'
}

function Stop-SpeedApp {
    Stop-UiRegressionApp $script:process
    if ($script:process) { $script:process.Dispose() }
    $script:process = $null
    $script:root = $null
}

function Open-SpeedTestPage {
    Select-SpeedNavigation ToolsNavItem
    $card = Wait-SpeedElement AutomationId SpeedTestCard 'Speed test Tools card'
    $card.SetFocus()
    $scrollItem = $null
    if ($card.TryGetCurrentPattern([System.Windows.Automation.ScrollItemPattern]::Pattern, [ref]$scrollItem)) {
        $scrollItem.ScrollIntoView()
    }
    $null = Wait-UiRegressionState { Test-UiRegressionElementVisible (Find-SpeedElement AutomationId SpeedTestCard) } 'reachable Speed test card'
    Invoke-SpeedElement (Find-SpeedElement AutomationId SpeedTestCard)
    $null = Wait-UiRegressionState { Test-UiRegressionElementVisible (Find-SpeedElement AutomationId SpeedTestScroll) } 'Speed test viewport'
    Show-SpeedTargets @('Start Cloudflare speed test') 'Speed test actions'
    $null = Wait-UiRegressionState { Test-UiRegressionElementVisible (Find-SpeedElement AutomationId StartTestButton) } 'Speed test page'
    Show-SpeedTargets @('Provider: Cloudflare, official speed-test engine') 'Speed test provider'
    Show-SpeedTargets @('About this test and privacy') 'Speed test About section'
    $about = Find-SpeedElement Name 'About this test and privacy'
    $expand = $null
    if ($about.TryGetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern, [ref]$expand) -and
        $expand.Current.ExpandCollapseState -ne [System.Windows.Automation.ExpandCollapseState]::Collapsed) {
        throw 'About this test must start collapsed so explanatory text stays out of the way.'
    }
    Show-SpeedTargets @('Historical speed test results') 'Speed test history section'
    $history = Find-SpeedElement Name 'Historical speed test results'
    $historyExpand = $history.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
    if ($historyExpand.Current.ExpandCollapseState -ne [System.Windows.Automation.ExpandCollapseState]::Collapsed) {
        throw 'Historical results must start collapsed.'
    }
    $historyExpand.Expand()
    $savedResults = if (Test-Path $env:FINGVIBE_UI_REVIEW_SPEED_HISTORY) {
        @(Get-Content $env:FINGVIBE_UI_REVIEW_SPEED_HISTORY -Raw | ConvertFrom-Json)
    } else { @() }
    $expectedHistory = if ($savedResults.Count) { 'Download: 312 Mbps' } else { 'No completed measurements saved.' }
    Show-SpeedTargets @($expectedHistory) 'saved speed history or empty state'
    $null = Wait-SpeedElement Name $expectedHistory 'history table content'
    $historyExpand.Collapse()
    Show-SpeedTargets @('Start Cloudflare speed test') 'Speed test actions after history'
    $start = (Find-SpeedElement AutomationId StartTestButton).Current.BoundingRectangle
    $downloadTitle = (Find-SpeedElement AutomationId DownloadGaugeTitle).Current.BoundingRectangle
    if (-not ($start.Bottom -le $downloadTitle.Top)) {
        throw 'Start test must precede the gauges.'
    }
}

function Start-SpeedFixtureRun([switch] $RememberDisclosure, [switch] $SkipDisclosure) {
    Show-SpeedTargets @('Start Cloudflare speed test') 'Start test'
    $start = Find-SpeedElement AutomationId StartTestButton
    $start.SetFocus()
    $null = Wait-UiRegressionState { (Find-SpeedElement AutomationId StartTestButton).Current.HasKeyboardFocus } 'keyboard focus on Start test'
    Invoke-SpeedElement $start
    if ($SkipDisclosure) {
        if (Find-SpeedElement Name 'Before you start') { throw 'Saved disclosure preference must suppress only the startup dialog.' }
        return
    }
    # Default consent remains per-run; fixtures replace only the engine, never the consent decision.
    $null = Wait-SpeedElement Name "Cloudflare's official engine sends measurement results to Cloudflare. This is not a local-only test." 'data-use confirmation'
    $confirm = Wait-UiRegressionState {
        $button = $script:root.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
            [System.Windows.Automation.AndCondition]::new(
                [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty,
                    $(if ($RememberDisclosure) { "Start test · Don't show again" } else { 'Start test' })),
                [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                    [System.Windows.Automation.ControlType]::Button)))
        if (Test-UiRegressionElementVisible $button) { $button }
    } 'confirmation Start test button'
    Invoke-SpeedElement $confirm
}

function Wait-SpeedResults([string] $Theme, [switch] $Wide) {
    $final = @('Download speed: 312 Mbps, Good', 'Upload speed: 19 Mbps, Fair', 'HTTP latency: 14.2 ms')
    foreach ($name in $final) {
        $null = Wait-SpeedElement Name $name "final result '$name'"
    }
    Wait-SpeedStatus 'Test complete.'
    # Final values replace the provisional ones in place and stay there after the run ends.
    Start-Sleep -Milliseconds 750
    foreach ($name in $final) {
        if (-not (Find-SpeedElement Name $name)) { throw "Final result '$name' must remain on its gauge after completion." }
    }
    Show-SpeedTargets $final "$Theme results"
    if ($Wide) {
        $downloadTitle = (Find-SpeedElement AutomationId DownloadGaugeTitle).Current.BoundingRectangle
        $downloadValue = (Find-SpeedElement AutomationId DownloadGaugeValue).Current.BoundingRectangle
        $uploadTitle = (Find-SpeedElement AutomationId UploadGaugeTitle).Current.BoundingRectangle
        $uploadValue = (Find-SpeedElement AutomationId UploadGaugeValue).Current.BoundingRectangle
        $latency = (Find-SpeedElement AutomationId LatencyResultText).Current.BoundingRectangle
        if ($downloadValue.Left -le $downloadTitle.Right -or
            -not ($uploadTitle.Left -gt $downloadValue.Right -or $uploadTitle.Top -gt $downloadValue.Bottom) -or
            $uploadValue.Top -le $uploadTitle.Bottom -or $latency.Top -le $uploadValue.Bottom -or
            $downloadValue.Height -le $uploadValue.Height) {
            throw 'Results must show the larger Download value beside its dial, then Upload (beside or below) with its value below and HTTP latency beneath.'
        }
    }
    Save-UiReviewWindowScreenshot $script:process.MainWindowHandle (Join-Path $ScreenshotDirectory "speed-test-results-$Theme.png")
    Show-SpeedTargets @('Historical speed test results') "$Theme history section"
    $history = Find-SpeedElement Name 'Historical speed test results'
    $historyExpand = $history.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
    $historyExpand.Expand()
    Show-SpeedTargets @('Download: 312 Mbps') "$Theme newly saved history"
    $null = Wait-SpeedElement Name 'Download: 312 Mbps' 'completed run appears in history without navigation'
    Save-UiReviewWindowScreenshot $script:process.MainWindowHandle (Join-Path $ScreenshotDirectory "speed-test-history-$Theme.png")
    $historyExpand.Collapse()
}

$environment = Save-UiRegressionEnvironment @('FINGVIBE_UI_REVIEW', 'FINGVIBE_UI_REVIEW_INVENTORY', 'FINGVIBE_UI_REVIEW_SNAPSHOT', 'FINGVIBE_UI_REVIEW_SPEED_TEST', 'FINGVIBE_UI_REVIEW_SPEED_HISTORY', 'FINGVIBE_UI_REVIEW_SPEED_PREFERENCES')
$fixture = Join-Path (Get-Location) "fingvibe-speed-test-ui-$([Guid]::NewGuid().ToString('N'))"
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
    $env:FINGVIBE_UI_REVIEW_SPEED_TEST = 'provisional,failed,results'
    $env:FINGVIBE_UI_REVIEW_SPEED_HISTORY = Join-Path $fixture 'speed-tests.json'
    $env:FINGVIBE_UI_REVIEW_SPEED_PREFERENCES = Join-Path $fixture 'speed-test-preferences.json'
    [SidebarReviewKeyboard]::SetHighContrastFlags($contrast -band (-bnot [uint32]1))

    $phase = Step-UiRegressionPhase $phase 'SpeedTest/provisional-cancel' -Directory $ScreenshotDirectory
    Start-SpeedApp
    Open-SpeedTestPage
    Start-SpeedFixtureRun
    foreach ($name in @('Download provisional speed: 63 Mbps, Fair', 'Upload provisional speed: 3 Mbps, Slow')) {
        $null = Wait-SpeedElement Name $name "provisional gauge '$name'"
    }
    $cancel = Find-SpeedElement AutomationId CancelTestButton
    if (-not $cancel -or -not $cancel.Current.IsEnabled -or -not $cancel.Current.IsKeyboardFocusable) {
        throw 'Cancel must be shown, enabled and keyboard reachable while a speed test runs.'
    }
    Show-SpeedTargets @('Download provisional speed: 63 Mbps, Fair', 'Upload provisional speed: 3 Mbps, Slow') 'provisional gauges'
    Save-UiReviewWindowScreenshot $script:process.MainWindowHandle (Join-Path $ScreenshotDirectory 'speed-test-provisional.png')
    Invoke-SpeedElement $cancel
    Wait-SpeedStatus 'Test cancelled. No completed results were recorded.'
    foreach ($name in @('Download provisional speed: no sample', 'Upload provisional speed: no sample')) {
        $null = Wait-SpeedElement Name $name "cleared gauge '$name'"
    }
    if (Find-SpeedElement AutomationId CancelTestButton) { throw 'Cancel must be hidden when no test is running.' }

    $phase = Step-UiRegressionPhase $phase 'SpeedTest/failed' -Directory $ScreenshotDirectory
    Start-SpeedFixtureRun
    Wait-SpeedStatus 'The Cloudflare measurement timed out. Check the connection and retry.'
    foreach ($name in @('Download provisional speed: no sample', 'Upload provisional speed: no sample', 'HTTP latency: no result')) {
        if (-not (Find-SpeedElement Name $name)) { throw "A failed run must leave no result: missing '$name'." }
    }
    if (Test-Path $env:FINGVIBE_UI_REVIEW_SPEED_HISTORY) { throw 'Cancelled, provisional and failed runs must not enter completed history.' }

    $phase = Step-UiRegressionPhase $phase 'SpeedTest/results-light' -Directory $ScreenshotDirectory
    Start-SpeedFixtureRun
    Wait-SpeedResults 'light' -Wide
    $null = Wait-UiRegressionState {
        if (-not (Test-Path $env:FINGVIBE_UI_REVIEW_SPEED_HISTORY)) { return $false }
        $history = @(Get-Content $env:FINGVIBE_UI_REVIEW_SPEED_HISTORY -Raw | ConvertFrom-Json)
        $history.Count -eq 1 -and $history[0].DownloadBps -eq 312400000 -and $history[0].Computer -and $history[0].RouteContext
    } 'completed speed measurement persisted'
    Select-SpeedNavigation OverviewNavItem
    $null = Wait-UiRegressionState {
        (Find-SpeedElement AutomationId DownloadText).Current.Name -eq '312 Mbps'
    } 'Overview shows actual completed download after navigation'
    $null = Wait-SpeedElement AutomationId SpeedGraph 'actual completed result graph'

    $phase = Step-UiRegressionPhase $phase 'SpeedTest/results-dark-narrow' -Directory $ScreenshotDirectory
    Select-SpeedNavigation DevicesNavItem
    $settings = Find-SpeedElement Name 'Settings'
    if (-not (Test-UiRegressionElementVisible $settings)) {
        Invoke-SpeedElement (Find-SpeedElement AutomationId TogglePaneButton)
        $settings = Find-SpeedElement Name 'Settings'
    }
    $settings.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Expand-UiReviewSettingsSection -Root $script:root -Section AppearanceSection
    $null = Wait-SpeedElement AutomationId ModePicker 'appearance settings'
    Set-UiReviewTheme -Root $script:root -Theme 'Standard Dark'
    Open-SpeedTestPage
    Start-SpeedFixtureRun
    Wait-SpeedResults 'dark'
    $null = [UiReviewNativeWindow]::SetWindowPos($script:process.MainWindowHandle, [IntPtr]::Zero, 0, 0, 640, 760, 0x0044)
    $final = @('Download speed: 312 Mbps, Good', 'Upload speed: 19 Mbps, Fair')
    $null = Wait-UiRegressionState {
        $download = (Find-SpeedElement AutomationId DownloadGaugeValue).Current.BoundingRectangle
        $upload = (Find-SpeedElement AutomationId UploadGaugeTitle).Current.BoundingRectangle
        $upload.Top -gt $download.Bottom
    } 'stacked narrow gauges'
    foreach ($name in @('Start Cloudflare speed test', $final[0], $final[1], 'HTTP latency: 14.2 ms')) {
        Show-SpeedTargets @($name) "narrow '$name'"
        if (-not (Test-UiRegressionElementWithin (Find-SpeedElement Name $name) (Find-SpeedElement AutomationId SpeedTestScroll) $script:root)) {
            throw "'$name' must stay inside the narrow Speed test page without horizontal scrolling."
        }
    }
    Save-UiReviewWindowScreenshot $script:process.MainWindowHandle (Join-Path $ScreenshotDirectory 'speed-test-narrow-dark.png')

    $phase = Step-UiRegressionPhase $phase 'SpeedTest/high-contrast' -Directory $ScreenshotDirectory
    Stop-SpeedApp
    [SidebarReviewKeyboard]::SetHighContrastFlags($contrast -bor 1)
    $env:FINGVIBE_UI_REVIEW_SPEED_TEST = 'results'
    Start-SpeedApp
    $null = Wait-UiRegressionState {
        (Find-SpeedElement AutomationId DownloadText).Current.Name -eq '312 Mbps'
    } 'Overview restores completed measurement after restart'
    Open-SpeedTestPage
    Start-SpeedFixtureRun
    Wait-SpeedResults 'high-contrast'
    $null = Wait-UiRegressionState {
        $history = @(Get-Content $env:FINGVIBE_UI_REVIEW_SPEED_HISTORY -Raw | ConvertFrom-Json)
        $history.Count -eq 3 -and @($history | Where-Object { $_.DownloadBps -ne 312400000 }).Count -eq 0
    } 'three completed results retained before reaching the five-result limit'
    Select-SpeedNavigation OverviewNavItem
    $null = Wait-UiRegressionState {
        (Find-SpeedElement AutomationId SpeedGraph).Current.Name -eq
            'Completed download tests, oldest to newest: 312 Mbps, 312 Mbps, 312 Mbps'
    } 'Overview graph contains exactly three actual completed fixture measurements'

    $phase = Step-UiRegressionPhase $phase 'SpeedTest/disclosure-preference' -Directory $ScreenshotDirectory
    Open-SpeedTestPage
    Start-SpeedFixtureRun -RememberDisclosure
    Wait-SpeedResults 'disclosure-saved'
    if (-not (Get-Content $env:FINGVIBE_UI_REVIEW_SPEED_PREFERENCES -Raw | ConvertFrom-Json).skipDisclosure) {
        throw "Don't show again must persist explicit consent."
    }
    Stop-SpeedApp
    Start-SpeedApp
    Open-SpeedTestPage
    Start-SpeedFixtureRun -SkipDisclosure
    Wait-SpeedResults 'disclosure-restored-after-restart'
    $null = Wait-UiRegressionState {
        $history = @(Get-Content $env:FINGVIBE_UI_REVIEW_SPEED_HISTORY -Raw | ConvertFrom-Json)
        $history.Count -eq 5
    } 'last five completed results retained'
    Select-SpeedNavigation OverviewNavItem
    $null = Wait-UiRegressionState {
        (Find-SpeedElement AutomationId SpeedGraph).Current.Name -eq
            'Completed download tests, oldest to newest: 312 Mbps, 312 Mbps, 312 Mbps, 312 Mbps, 312 Mbps'
    } 'Overview shows all five saved completed tests'
    Open-SpeedTestPage
    $about = Find-SpeedElement Name 'About this test and privacy'
    $about.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Show-SpeedTargets @('Show startup disclosure again') 'restore startup disclosure'
    Invoke-SpeedElement (Find-SpeedElement Name 'Show startup disclosure again')
    if ((Get-Content $env:FINGVIBE_UI_REVIEW_SPEED_PREFERENCES -Raw | ConvertFrom-Json).skipDisclosure) {
        throw 'Restoring startup disclosure must clear persisted suppression.'
    }
    Show-SpeedTargets @('Start Cloudflare speed test') 'restored startup disclosure'
    Invoke-SpeedElement (Find-SpeedElement AutomationId StartTestButton)
    $null = Wait-SpeedElement Name "Cloudflare's official engine sends measurement results to Cloudflare. This is not a local-only test." 'restored disclosure dialog'
    Invoke-SpeedElement (Wait-SpeedElement Name 'Cancel' 'cancel restored disclosure')
}
catch {
    $failure = $_
    Write-Host $failure
    Write-Host $failure.ScriptStackTrace
    if ($script:process -and -not $script:process.HasExited) {
        try { Save-UiReviewWindowScreenshot $script:process.MainWindowHandle (Join-Path $ScreenshotDirectory 'speed-test-failure.png') }
        catch { Write-Warning "Could not capture speed test failure: $_" }
    }
    throw $failure
}
finally {
    Invoke-UiRegressionCleanup -PrimaryFailed ($null -ne $failure) -Steps @(
        { if ($phase) { Complete-UiRegressionPhase -Phase $phase -Directory $ScreenshotDirectory -Succeeded ($null -eq $failure) } },
        { Stop-SpeedApp },
        { [SidebarReviewKeyboard]::SetHighContrastFlags($contrast) },
        { Restore-UiRegressionEnvironment $environment },
        { if (Test-Path -LiteralPath $fixture) { Remove-Item -LiteralPath $fixture -Recurse -Force } }
    )
}
