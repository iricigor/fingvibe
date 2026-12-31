# Page contracts: shell, Tools and extracted page view layout.
    $pageViews = @{
        OverviewPage = "OverviewPageView"
        NetworkPage = "NetworkPageView"
        NetworkActivityPage = "NetworkActivityPageView"
        DevicesPage = "DevicesPageView"
        DevicePage = "DeviceDetailsPageView"
        PeopleRoomsPage = "PeopleRoomsPageView"
        PersonDetailPage = "PersonDetailsPageView"
        RoomDetailPage = "RoomDetailsPageView"
        RoomMapPage = "RoomMapPageView"
        SettingsPage = "SettingsPageView"
    }
    $appDirectory = Join-Path $PSScriptRoot "..\src\FingVibe.App"
    $overview = [xml](Get-Content (Join-Path $appDirectory 'Views\OverviewPageView.xaml') -Raw)
    $overviewCode = Get-Content (Join-Path $appDirectory 'Views\OverviewPageView.xaml.cs') -Raw
    $peopleStrip = $overview.SelectSingleNode("//*[@*[local-name()='Name']='PeopleStrip']")
    $graph = $overview.SelectSingleNode("//*[@*[local-name()='Name']='SpeedGraph']")
    $internetDecoration = $overview.SelectSingleNode("//*[@*[local-name()='Name']='InternetCard']//*[local-name()='Path']")
    if ($peopleStrip.SelectSingleNode("ancestor::*[local-name()='ScrollViewer' and @HorizontalScrollMode='Enabled']") -or
        -not $peopleStrip.SelectSingleNode(".//*[local-name()='WrapGrid']") -or
        $overviewCode -notmatch 'panel.ItemWidth = Math.Floor\(PeopleStrip.ActualWidth / columns\)' -or
        $graph.GetAttribute('Visibility') -ne 'Collapsed' -or
        $overviewCode -notmatch 'SpeedGraph.Visibility = latest is null \? Visibility.Collapsed : Visibility.Visible' -or
        -not $internetDecoration.HasAttribute('Height') -or
        -not $overview.SelectSingleNode("//*[@*[local-name()='Name']='ProviderLogoFallback']") -or
        @($overview.SelectNodes("//*[local-name()='FontIcon' and @AutomationProperties.AccessibilityView='Raw']")).Count -lt 6) {
        throw 'Overview must fit people to available width, collapse empty graph space, bound decoration height and show decorative heading/fallback icons.'
    }
    $columns = $overview.SelectNodes("//*[@*[local-name()='Name']='OverviewMetricsGrid']/*[local-name()='Grid.ColumnDefinitions']/*")
    if ($columns.Count -ne 2 -or @($columns | Where-Object { $_.GetAttribute('Width') -ne '*' }).Count) {
        throw 'Overview must have two equal-width columns.'
    }
    $rows = $overview.SelectNodes("//*[@*[local-name()='Name']='OverviewMetricsGrid']/*[local-name()='Grid.RowDefinitions']/*")
    if ($rows.Count -ne 2 -or $overviewCode -notmatch 'rowCount = compact \? 4 : 2') {
        throw 'Overview must not reserve empty stacked-layout rows in its two-column layout.'
    }
    $lanColumn = $overview.SelectSingleNode("//*[@*[local-name()='Name']='LanColumn']")
    $unlabeledCard = $overview.SelectSingleNode("//*[@*[local-name()='Name']='UnlabeledCard']")
    $showMore = $overview.SelectSingleNode("//*[@*[local-name()='Name']='ShowMoreUnlabeledButton']")
    $review = $overview.SelectSingleNode("//*[@*[local-name()='Name']='ReviewUnlabeledButton']")
    if ($lanColumn.GetAttribute('VerticalAlignment') -ne 'Top' -or
        $lanColumn.GetAttribute('SizeChanged') -ne 'UnlabeledCard_SizeChanged' -or
        $unlabeledCard.GetAttribute('SizeChanged') -ne 'UnlabeledCard_SizeChanged' -or
        $showMore.GetAttribute('Content') -ne 'Show more...' -or
        $showMore.GetAttribute('Grid.Row') -ne '2' -or
        $showMore.GetAttribute('Click') -ne $review.GetAttribute('Click') -or
        $showMore.GetAttribute('Visibility') -ne 'Collapsed' -or
        $overviewCode -notmatch 'UnlabeledCard.MaxHeight = LanColumn.ActualHeight' -or
        $overviewCode -notmatch 'UnlabeledCard.Height = overflow \? LanColumn.ActualHeight : double.NaN' -or
        $overviewCode -notmatch 'OverviewVisualPresentation.PreviewRowCount' -or
        $overviewCode -notmatch 'ContentTemplate = UnlabeledPreview.ItemTemplate' -or
        $overviewCode -notmatch 'ShowMoreUnlabeledButton.Visibility = overflow \? Visibility.Visible : Visibility.Collapsed') {
        throw 'Overview must cap the preview to intrinsic LAN height, fit complete rows, and route a conditional bottom Show more link through the existing review action.'
    }
    foreach ($removed in @('OverviewVersionText', 'AboutVersionText', 'OverviewSetupText', 'OpenPortDevicesCard')) {
        if ($overview.SelectSingleNode("//*[@*[local-name()='Name']='$removed']")) { throw "Overview must not repeat $removed." }
    }
    if ($overview.OuterXml -match 'RequestedTheme=' -or
        -not $overview.SelectSingleNode("//*[local-name()='Border' and @*[local-name()='Name']='ProviderLogo' and @Grid.Column='1' and @CornerRadius='12']") -or
        -not $overview.SelectSingleNode("//*[local-name()='PersonIcon']") -or
        $overviewCode -notmatch 'Grid.SetColumnSpan\(card, compact \? 2 : 1\)' -or
        $overviewCode -notmatch 'OverviewVisualPresentation.SpeedPoints' -or
        $overviewCode -notmatch 'BezierSegment' -or
        $overviewCode -notmatch 'Append\(new Point\(width, points\[\^1\].Y\)\)' -or
        $overviewCode -notmatch 'OverviewVisualPresentation.SpeedCurveControls' -or
        $overviewCode -notmatch 'Point1 = new\(controls.First.X, controls.First.Y\)' -or
        $overviewCode -notmatch 'Point2 = new\(controls.Second.X, controls.Second.Y\)' -or
        $overviewCode -notmatch 'area.IsClosed = true' -or
        $overviewCode -notmatch 'LinearGradientBrush') {
        throw 'Overview must respect appearance, put the provider logo right, reuse person icons, stack columns and render actual evenly spaced speed points.'
    }
    $clipboardCode = [regex]::Match($overviewCode, '(?s)private void CopyPublicIp_Click.*?(?=private void ViewNetworkButton_Click)').Value
    $copyButton = $overview.SelectSingleNode("//*[@*[local-name()='Name']='CopyPublicIpButton']")
    $previewRow = $overview.SelectSingleNode("//*[@*[local-name()='Name']='UnlabeledPreview']//*[local-name()='DataTemplate']")
    $footer = $overview.SelectSingleNode("//*[@*[local-name()='Name']='FooterLinks']")
    if ($copyButton.GetAttribute('Opacity') -ne '0' -or
        -not $copyButton.HasAttribute('GotFocus') -or -not $copyButton.HasAttribute('LostFocus') -or
        $overviewCode -notmatch '_publicIpHovered \|\| CopyPublicIpButton.FocusState is FocusState.Keyboard or FocusState.Programmatic' -or
        $overviewCode -notmatch 'latest is null \? "Test internet speed" : "Test speed again"' -or
        $previewRow.SelectNodes(".//*[local-name()='TextBlock']").Count -ne 3 -or
        $previewRow.SelectSingleNode(".//*[local-name()='Ellipse']") -or
        $footer.SelectNodes("./*[local-name()='Button']").Count -ne 4 -or
        $footer.SelectNodes(".//*[local-name()='FontIcon']").Count -ne 4 -or
        $overviewCode -notmatch 'footerRows = compact \? 4 : 1') {
        throw 'Overview must reveal Copy on hover/focus, label the speed action clearly, use three device table cells, and retain responsive icon footer actions.'
    }
    $tableHeader = $overview.SelectSingleNode("//*[@*[local-name()='Name']='UnlabeledTableHeader']")
    Assert-Equal @($tableHeader.SelectNodes("./*[local-name()='TextBlock']") | ForEach-Object { $_.GetAttribute('Text') }) @('Device', 'First seen', 'Vendor') 'Unlabeled table headings'
    Assert-Equal @($previewRow.SelectNodes(".//*[local-name()='ColumnDefinition']") | ForEach-Object { $_.GetAttribute('Width') }) `
        @($tableHeader.SelectNodes(".//*[local-name()='ColumnDefinition']") | ForEach-Object { $_.GetAttribute('Width') }) 'Unlabeled table column alignment'
    if ($overviewCode -notmatch 'UnlabeledTableHeader.Visibility = summary.UnlabeledPreview.Count > 0 \? Visibility.Visible : Visibility.Collapsed' -or
        @($previewRow.SelectNodes(".//*[local-name()='TextBlock' and @AutomationProperties.Name]")).Count -ne 3 -or
        -not $previewRow.SelectSingleNode(".//*[local-name()='Border' and @ToolTipService.ToolTip='{x:Bind AccessibleDescription}']")) {
        throw 'Unlabeled table must hide empty headings and retain column-aware accessibility and complete row tooltips.'
    }
    if ($tableHeader.GetAttribute('SizeChanged') -ne 'UnlabeledTable_SizeChanged' -or
        $previewRow.SelectSingleNode(".//*[local-name()='Grid' and @Loaded='UnlabeledRow_Loaded' and @Unloaded='UnlabeledRow_Unloaded']") -eq $null -or
        $overviewCode -notmatch 'label.Measure\(new Size\(double.PositiveInfinity, double.PositiveInfinity\)\)' -or
        $overviewCode -notmatch '_unlabeledRowGrids.Prepend\(UnlabeledTableHeader\)' -or
        $overviewCode -notmatch 'OverviewVisualPresentation.TableColumnWidths' -or
        $previewRow.SelectSingleNode(".//*[local-name()='Thumb' or local-name()='GridSplitter']")) {
        throw 'Unlabeled table must measure content and automatically share widths across header and loaded rows without resize handles.'
    }
    if ($clipboardCode -notmatch 'Clipboard.Flush\(\)' -or
        $clipboardCode -notmatch 'AutomationLiveSetting.Polite' -or
        $clipboardCode -notmatch 'COMException' -or $clipboardCode -match 'LocationText.Text\s*=' -or
        $overviewCode -notmatch 'label.Measure\(new Size\(labelWidth, double.PositiveInfinity\)\)' -or
        $overviewCode -notmatch 'SpeedGraph.Height = Math.Max' -or
        $overviewCode -notmatch 'TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center') {
        throw 'Overview copy feedback must preserve location and announce success/error separately; enlarged graph labels must wrap and expand the canvas rather than clip.'
    }
    $overviewShell = Get-Content (Join-Path $appDirectory 'MainWindow.Overview.cs') -Raw
    $closingShell = Get-Content (Join-Path $appDirectory 'MainWindow.xaml.cs') -Raw
    $speedCode = Get-Content (Join-Path $appDirectory 'Tools\SpeedTestPage.xaml.cs') -Raw
    $speedDocument = [xml](Get-Content (Join-Path $appDirectory 'Tools\SpeedTestPage.xaml') -Raw)
    $historySection = $speedDocument.SelectSingleNode("//*[@*[local-name()='Name']='SpeedHistoryExpander']")
    $historyScroll = $historySection.SelectSingleNode(".//*[@*[local-name()='Name']='SpeedHistoryScroll']")
    $historyTemplate = $historySection.SelectSingleNode(".//*[local-name()='DataTemplate']")
    $historyHeader = $historySection.SelectSingleNode(".//*[local-name()='Grid' and @AutomationProperties.Name='Speed history columns']")
    if ($historySection.LocalName -ne 'Expander' -or $historySection.GetAttribute('IsExpanded') -ne 'False' -or
        $historyScroll.GetAttribute('HorizontalScrollBarVisibility') -ne 'Auto' -or
        $historyScroll.GetAttribute('VerticalScrollMode') -ne 'Disabled' -or
        $historyTemplate.SelectNodes(".//*[local-name()='TextBlock' and @AutomationProperties.Name]").Count -ne 4) {
        throw 'Speed history must start collapsed, show four accessible table cells, and scroll horizontally within the page.'
    }
    Assert-Equal @($historyHeader.SelectNodes(".//*[local-name()='ColumnDefinition']") | ForEach-Object { $_.GetAttribute('Width') }) `
        @($historyTemplate.SelectNodes(".//*[local-name()='ColumnDefinition']") | ForEach-Object { $_.GetAttribute('Width') }) 'Speed history table column alignment'
    Assert-Equal @($historyHeader.SelectNodes("./*[local-name()='TextBlock']") | ForEach-Object { $_.GetAttribute('Text') }) `
        @('Date', 'Download', 'Computer', 'Internet route') 'Speed history saved fields'
    $toolsCode = Get-Content (Join-Path $appDirectory 'Tools\ToolsPage.xaml.cs') -Raw
    if ($overviewShell -notmatch 'ToolsPage.ShowSpeedHistory\(_completedSpeedTests, _speedHistoryError\)' -or
        $toolsCode -notmatch 'SpeedTestView.ShowSpeedHistory\(results, error\)' -or
        $speedCode -notmatch 'results.OrderByDescending\(result => result.CompletedAt\)' -or
        $speedCode -notmatch 'SpeedHistoryMessage.Text = error \?\?' -or
        $speedCode -notmatch 'SpeedHistoryScroll.Visibility = results.Count == 0 \? Visibility.Collapsed : Visibility.Visible') {
        throw 'Speed history must reuse persisted results and storage failures, show newest first, and handle empty history explicitly.'
    }
    if ($speedCode -notmatch 'SecondaryButtonText = .*Don.t show again' -or
        $speedCode -notmatch '_preferences\?\.LoadSkipDisclosure\(\) == true' -or
        $speedCode -notmatch 'ContentDialogResult.Secondary' -or
        $speedCode -notmatch 'SaveDisclosurePreference\(true\)' -or
        $speedCode -notmatch 'RestoreDisclosure_Click' -or
        $overviewCode -notmatch '_unlabeledRows = summary.UnlabeledPreview' -or
        $overviewCode -notmatch 'UnlabeledPreview.ItemsSource = _visibleUnlabeledRows' -or
        -not $overview.SelectSingleNode("//*[local-name()='FontIcon' and @Visibility='{x:Bind HasOverviewResponse}']")) {
        throw 'Overview must preview unlabeled evidence and mark responding people; disclosure suppression must be explicit, persisted and reversible.'
    }
    $personTemplate = $peopleStrip.SelectSingleNode("./*[local-name()='ItemsControl.ItemTemplate']/*[local-name()='DataTemplate']")
    if ($personTemplate.SelectSingleNode(".//*[local-name()='TextBlock' and @Text='{x:Bind RespondedCountText}']") -or
        -not $personTemplate.SelectSingleNode(".//*[local-name()='ItemsControl' and @ItemsSource='{x:Bind OverviewDevices}']") -or
        -not $personTemplate.SelectSingleNode(".//*[local-name()='FontIcon' and @Opacity='{x:Bind Opacity}' and @AutomationProperties.Name='{x:Bind Description}']") -or
        -not $personTemplate.SelectSingleNode(".//*[local-name()='Border' and @Visibility='{x:Bind HasKnownNoOverviewResponse}' and @Background='{ThemeResource SystemFillColorCriticalBrush}']") -or
        $overviewCode -notmatch 'HighContrast \? 0 : 0.18' -or
        $overviewCode -notmatch 'summary.PeopleRows\(peopleRooms, assignedDevices\)') {
        throw 'Overview people must show assigned-device artwork with response opacity, evidence-based red/green shading, accessible tooltips, and no decorative shading in high contrast.'
    }
    $routeCapture = [regex]::Match($speedCode, '(?s)private static string CaptureInternetRouteContext.*?(?=private async Task RunUiReviewFixtureAsync)').Value
    if ($routeCapture -match 'catch \(Exception\)' -or $routeCapture -notmatch 'COMException' -or
        $routeCapture -notmatch 'Route context could not be captured:' -or
        $speedCode -notmatch 'RouteContextNotice.Visibility = routeUnavailable \? Visibility.Visible : Visibility.Collapsed') {
        throw 'Missing or failed Windows route context must remain explicit and visible, with only expected Windows failures caught.'
    }
    $bridgeHandling = [regex]::Match($speedCode, '(?s)private void HandleBridgePayload.*?(?=private static string CaptureInternetRouteContext)').Value
    if ($overviewShell -notmatch '_isScanning \|\| !_overviewRunAllowsPositiveState \|\| _snapshotError is not null' -or
        $overviewShell -notmatch '_pendingSpeedHistory = SaveSpeedHistoryAsync' -or
        $closingShell -notmatch '_pendingSpeedHistory.IsCompleted' -or $closingShell -notmatch 'await _pendingSpeedHistory' -or
        $bridgeHandling -notmatch '(?s)_session.Apply\(message\).*?SpeedTestSessionStatus.Cancelled.*?case "result":.*?Completed\?\.Invoke') {
        throw 'Overview must suppress positive-zero during scan/error states, save only accepted successful final callbacks and drain pending persistence on normal close.'
    }
    foreach ($roomView in @("RoomIconPicker", "PersonDevicePreview", "RoomsPageView",
        "PeopleRoomsPageView", "RoomDetailsPageView", "DevicesPageView")) {
        $roomDocument = [xml](Get-Content (Join-Path $appDirectory "Views\$roomView.xaml") -Raw)
        foreach ($roomIcon in $roomDocument.SelectNodes("//*[local-name()='RoomIcon']")) {
            if ($roomIcon.GetAttribute("Foreground") -notin @(
                "{ThemeResource TextFillColorPrimaryBrush}", "{ThemeResource TextFillColorSecondaryBrush}")) {
                throw "$roomView room artwork must use a theme foreground instead of ContentControl's fixed default black."
            }
        }
    }
    foreach ($pagePath in @(
        "Views\OverviewPageView.xaml",
        "Views\NetworkPageView.xaml",
        "Views\NetworkActivityPageView.xaml",
        "Views\DevicesPageView.xaml",
        "Views\DeviceDetailsPageView.xaml",
        "Views\PeopleRoomsPageView.xaml",
        "Views\PersonDetailsPageView.xaml",
        "Views\RoomDetailsPageView.xaml",
        "Views\RoomMapPageView.xaml",
        "Views\SettingsPageView.xaml",
        "Tools\ToolsPage.xaml",
        "Tools\AboutPage.xaml",
        "Tools\DatabaseBackupsPage.xaml",
        "Tools\FingImportPage.xaml",
        "Tools\NetworkHealthPage.xaml",
        "Tools\ServiceStatusPage.xaml",
        "Tools\SpeedTestPage.xaml",
        "Tools\SqlEditorPage.xaml"
    )) {
        $pageDocument = [xml](Get-Content (Join-Path $appDirectory $pagePath) -Raw)
        $headerElements = @(
            $pageDocument.SelectNodes("//*[contains(@Style,'ScannerPageTitleStyle') or contains(@Style,'PageHeaderTitleStyle')]")
            $pageDocument.SelectNodes("//*[@*[local-name()='Name' and .='HeaderGrid']]")
            $pageDocument.SelectNodes("//*[@*[local-name()='Name' and .='PeopleRoomsHeadingRow']]")
            $pageDocument.SelectNodes("//*[@*[local-name()='Name' and .='PersonDetailName']]")
            $pageDocument.SelectNodes("//*[@*[local-name()='Name' and .='RoomDetailName']]")
            $pageDocument.SelectNodes("//*[@AutomationProperties.Name]") |
                Where-Object { $_.GetAttribute("AutomationProperties.Name") -like "Back to *" }
            $pageDocument.SelectNodes("//*[local-name()='PageBackButton']")
        )
        if ($headerElements.Count -eq 0) {
            throw "$pagePath must expose its fixed page-header contract."
        }
        foreach ($headerElement in $headerElements) {
            if ($headerElement.SelectSingleNode("ancestor::*[local-name()='ScrollViewer']")) {
                throw "$pagePath places a page heading or Back control inside a ScrollViewer; headers must remain stationary while the body scrolls."
            }
        }
    }
    $serviceStatusCode = Get-Content (Join-Path $appDirectory "Tools\ServiceStatusPage.xaml.cs") -Raw
    $serviceHeadline = [regex]::Match($serviceStatusCode, '(?s)private TextBlock Headline\(.*?(?=\r?\n    private )').Value
    if ($serviceHeadline -notmatch 'TextWrapping = TextWrapping.NoWrap' -or
        $serviceHeadline -notmatch 'TextTrimming = TextTrimming.CharacterEllipsis' -or
        $serviceHeadline -notmatch 'MaxLines = 1') {
        throw "Service status messages must stay on one line and trim long incident titles with an ellipsis."
    }
    $serviceStatusDocument = [xml](Get-Content (Join-Path $appDirectory "Tools\ServiceStatusPage.xaml") -Raw)
    $serviceAttention = $serviceStatusDocument.SelectSingleNode("//*[@*[local-name()='Name']='AttentionSection']")
    $serviceEntries = $serviceStatusDocument.SelectSingleNode("//*[@*[local-name()='Name']='EntriesPanel']")
    if (-not $serviceAttention -or -not $serviceEntries -or
        $serviceAttention.ParentNode -ne $serviceEntries.ParentNode.ParentNode -or
        $serviceAttention.SelectSingleNode("following-sibling::*//*[@*[local-name()='Name']='EntriesPanel']") -eq $null -or
        $serviceStatusDocument.SelectSingleNode("//*[@*[local-name()='Name']='HeaderRow']") -or
        $serviceStatusCode -notmatch 'Header = _narrow == true \? NarrowProvider' -or
        $serviceStatusCode -notmatch 'expander.Content = DetailsPanel') {
        throw "Service status must lead with attention cards, followed by contained provider chips and an inline expandable inspector, not a table."
    }
    & {
        $serviceUiAst = [Management.Automation.Language.Parser]::ParseFile(
            (Join-Path $PSScriptRoot 'NetworkHealth.Ui.Tests.ps1'), [ref]$null, [ref]$null)
        $attentionAssertion = $serviceUiAst.Find({
            param($node)
            $node -is [Management.Automation.Language.IfStatementAst] -and
                $node.Clauses[0].Item1.Extent.Text -like '*$attentionIds*'
        }, $true)
        if (-not $attentionAssertion) { throw 'Expected the native Service status attention-card assertion.' }
        $compareAttention = [scriptblock]::Create($attentionAssertion.Clauses[0].Item1.Extent.Text)
        $expectedIds = @('ServiceStatusAttentionHeadline-google-cloud', 'ServiceStatusAttentionHeadline-cloudflare-network',
            'ServiceStatusAttentionHeadline-cloudflare-dns', 'ServiceStatusAttentionHeadline-github-actions')
        foreach ($case in @(
            @{ Ids = @($expectedIds[3..0]); Reject = $false; Name = 'matching cards in a different order' },
            @{ Ids = @($expectedIds[0..2]); Reject = $true; Name = 'a missing attention card' },
            @{ Ids = @($expectedIds + 'ServiceStatusAttentionHeadline-microsoft-outlook'); Reject = $true; Name = 'an unexpected healthy card' }
        )) {
            $attentionIds = $case.Ids
            $reject = & $compareAttention
            if ($reject -isnot [bool]) { throw 'The native attention-card comparison must return a Boolean, not a joined string.' }
            Assert-Equal $reject $case.Reject "Native attention-card assertion rejects $($case.Name)"
        }
        $detailsConditions = @($serviceUiAst.FindAll({
            param($node)
            $node -is [Management.Automation.Language.ScriptBlockExpressionAst] -and
                $node.ScriptBlock.Extent.Text -like '*Find-ServiceStatusId "ServiceStatusDetailsTitle"*'
        }, $true))
        Assert-Equal $detailsConditions.Count 2 'Both native service-selection waits must check current details'
        $detailsElements = @{}
        function Find-ServiceStatusId([string] $Id, [switch] $Optional) {
            $element = $detailsElements[$Id]
            if (-not $element -and -not $Optional) { throw "Missing Service status element: $Id." }
            return $element
        }
        foreach ($detailsCondition in $detailsConditions) {
            $condition = $detailsCondition.ScriptBlock.GetScriptBlock()
            $detailsElements.Clear()
            Assert-Equal (& $condition) $false 'Selection waits while the details panel is detached'
            $detailsElements['ServiceStatusDetailsTitle'] = [pscustomobject]@{
                Current = [pscustomobject]@{ Name = 'Previous service' }
            }
            $detailsElements['ServiceStatusDetailsRecovery'] = [pscustomobject]@{
                Current = [pscustomobject]@{ Name = 'Service status is unknown; retry.' }
            }
            Assert-Equal (& $condition) $false 'Selection waits until details identify the newly selected service'
            $detailsElements['ServiceStatusDetailsTitle'].Current.Name =
                if ($detailsCondition.Extent.Text -like '*Google Cloud*') { 'Google Google Cloud - Infrastructure' }
                else { 'GitHub Actions - Infrastructure' }
            Assert-Equal (& $condition) $true 'Selection completes only when the expected service details appear'
            if ($detailsCondition.Extent.Text -like '*ServiceStatusDetailsRecovery*') {
                $detailsElements.Remove('ServiceStatusDetailsRecovery')
                Assert-Equal (& $condition) $false 'Unavailable-feed selection also waits for its recovery guidance'
            }
        }
    }
    $roomMapDocument = [xml](Get-Content (Join-Path $appDirectory "Views\RoomMapPageView.xaml") -Raw)
    $roomMapCode = Get-Content (Join-Path $appDirectory "Views\RoomMapPageView.xaml.cs") -Raw
    $roomMapLayoutCode = Get-Content (Join-Path $PSScriptRoot "..\src\FingVibe.Core\Models\RoomMapLayout.cs") -Raw
    $roomMapShellCode = Get-Content (Join-Path $appDirectory "MainWindow.RoomMap.cs") -Raw
    if ($roomMapCode -notmatch 'AddConnections\(\s*layout\.Connections' -or
        $roomMapCode -notmatch 'internal void RestoreNavigation' -or
        $roomMapCode -notmatch 'DeviceRequested\?\.\s*Invoke' -or
        $roomMapCode -notmatch 'RoomRequested\?\.\s*Invoke' -or
        $roomMapCode -notmatch 'QuadraticBezierSegment' -or
        $roomMapCode -notmatch 'ControlStrongStrokeColorDefaultBrush' -or
        $roomMapCode -notmatch 'ThemeShadow' -or
        $roomMapCode -notmatch 'new Vector3\(0,\s*0,\s*12\)' -or
        $roomMapLayoutCode -notmatch 'RouteConnections' -or
        $roomMapShellCode -notmatch 'ReturnToRoomMap') {
        throw "Room map must render immutable conceptual routes and route device/room activation through origin-aware shell return navigation."
    }
    $roomMapBackButton = $roomMapDocument.SelectSingleNode(
        "//*[@*[local-name()='Name']='RoomMapBackButton']")
    $roomMapOnlineOnly = $roomMapDocument.SelectSingleNode(
        "//*[@*[local-name()='Name']='RoomMapOnlineOnlySwitch']")
    if ($roomMapBackButton.LocalName -cne "PageBackButton" -or
        $roomMapBackButton.GetAttribute("Destination") -cne "Rooms" -or
        $roomMapBackButton.HasAttribute("Style") -or
        $roomMapOnlineOnly.GetAttribute("IsOn") -cne "True" -or
        $roomMapOnlineOnly.GetAttribute("OnContent") -cne "Only online" -or
        $roomMapOnlineOnly.GetAttribute("OffContent") -cne "All devices" -or
        $roomMapOnlineOnly.HasAttribute("Header")) {
        throw "Room map must use the shared Back control (Back to Rooms by default) and start with Only online enabled."
    }
    $roomMapActions = $roomMapDocument.SelectSingleNode("//*[@*[local-name()='Name']='RoomMapActions']")
    $roomMapExport = $roomMapDocument.SelectSingleNode("//*[@*[local-name()='Name']='RoomMapExportButton']")
    $roomMapHint = $roomMapDocument.SelectSingleNode("//*[@AutomationProperties.AutomationId='RoomMapHintButton']")
    $roomMapDisclaimer = $roomMapDocument.SelectSingleNode("//*[@*[local-name()='Name']='RoomMapDisclaimer']")
    if ($roomMapActions.GetAttribute("Orientation") -cne "Horizontal" -or
        -not [object]::ReferenceEquals($roomMapOnlineOnly.ParentNode, $roomMapActions) -or
        -not [object]::ReferenceEquals($roomMapExport.ParentNode, $roomMapActions) -or
        -not [object]::ReferenceEquals($roomMapHint.ParentNode, $roomMapActions) -or
        $roomMapDisclaimer.ParentNode.LocalName -cne "Flyout" -or
        $roomMapDisclaimer.GetAttribute("Text") -notlike '*not discovered topology*' -or
        $roomMapCode -notmatch 'RoomMapSummaryRow\.DesiredSize\.Width <= RoomMapPage\.ActualWidth' -or
        $roomMapCode -notmatch 'Orientation\.Horizontal : Orientation\.Vertical') {
        throw "Room map must compact actions and summaries when they fit, adapt when constrained, and preserve the conceptual disclaimer in a keyboard-accessible hint."
    }
    if ($roomMapCode -notmatch 'RoomMapScroll\.ViewportWidth' -or
        $roomMapCode -notmatch 'padding\.Left - padding\.Right' -or
        $roomMapCode -notmatch 'Math\.Floor\(viewportWidth > 0 \? Math\.Min\(contentWidth, viewportWidth\)' -or
        $roomMapCode -match 'RoomMapScroll\.ActualWidth - 16') {
        throw "Room map must fit its usable viewport after shared scrollbar padding instead of leaving persistent horizontal overflow."
    }
    $deviceTileCode = [regex]::Match($roomMapCode, '(?s)private void AddDevice\(.*?(?=\r?\n    private void AddAnchor)').Value
    $deviceNameCode = [regex]::Match($deviceTileCode, '(?s)var text = new TextBlock\s*\{.*?\r?\n        \};').Value
    if ($deviceNameCode -notmatch 'Text = device.Name,' -or
        $deviceNameCode -notmatch 'FontFamily = new FontFamily\("Segoe UI Emoji"\)' -or
        $deviceTileCode -notmatch 'FontFamily = DeviceIconFonts.Family\(artwork.FontFamily\)') {
        throw "Room map device names must preserve emoji sequences with the Devices list font while keeping device artwork in its icon font."
    }
    if ($deviceTileCode -notmatch 'TextWrapping = TextWrapping.Wrap,\s*MaxLines = 2' -or
        $deviceTileCode -match 'CompactStatusText|TextWrapping = onlyOnline|MaxLines = onlyOnline' -or
        $deviceTileCode -notmatch 'if \(device.Status != RoomMapDeviceStatus.Online\)' -or
        $deviceTileCode -notmatch 'RoomMapDeviceStatus.Offline \? "\\uE711" : "\\uE897"' -or
        $deviceTileCode -notmatch 'SetAccessibilityView\(statusIcon, AccessibilityView.Raw\)' -or
        $deviceTileCode -notmatch 'SetName\(tile, device.AccessibleName' -or
        $deviceTileCode -notmatch 'SetToolTip\(tile, .*device.StatusText') {
        throw "Room map names must use two lines in both modes, with distinct decorative offline/unknown icons and full accessible/tooltip status instead of status text."
    }
    $unassignedSummary = $roomMapDocument.SelectSingleNode(
        "//*[@*[local-name()='Name']='RoomMapUnassignedSummaryText']")
    if ($unassignedSummary.LocalName -cne "TextBlock" -or
        $unassignedSummary.GetAttribute("AutomationProperties.AutomationId") -cne "RoomMapUnassignedSummary" -or
        $unassignedSummary.HasAttribute("IsTabStop") -or
        $roomMapCode -notmatch 'SetAutomationId\(strip, "RoomMapUnassigned"\)') {
        throw "Room map must keep the unassigned summary as static text and the focusable strip as RoomMapUnassigned."
    }
    if ($roomMapCode -notmatch 'foreach \(var group in layout.UnassignedGroups\)' -or
        $roomMapCode -notmatch '"RoomMapPersonalDevices"' -or
        $roomMapCode -notmatch '"RoomMapNonPersonalDevices"' -or
        $roomMapCode -notmatch 'AutomationHeadingLevel.Level3' -or
        $roomMapCode -notmatch 'No online devices in this group' -or
        $roomMapLayoutCode -notmatch 'PersonId = assignment\?\.PersonId' -or
        $roomMapLayoutCode -notmatch 'PersonId = slot.Assignment\?\.PersonId') {
        throw "Room map must expose separate accessible no-room group headings, filter states and effective ordinary/linked/virtual Person assignments."
    }
    $peopleRoomsDocument = [xml](Get-Content (Join-Path $appDirectory "Views\PeopleRoomsPageView.xaml") -Raw)
    $peopleRoomsCode = Get-Content (Join-Path $appDirectory "Views\PeopleRoomsPageView.xaml.cs") -Raw
    $headingRow = $peopleRoomsDocument.SelectSingleNode("//*[@*[local-name()='Name']='PeopleRoomsHeadingRow']")
    if (-not $headingRow) { throw "People & rooms must expose its shared icon/title layout." }
    $headingIcon = $headingRow.SelectSingleNode("./*[local-name()='PageHeaderIcon']")
    $headingTitle = $headingRow.SelectSingleNode("./*[local-name()='TextBlock']")
    if (-not $headingIcon -or $headingIcon.GetAttribute("Icon") -cne "people-rooms" -or
        $headingIcon.HasAttribute("Width") -or $headingIcon.HasAttribute("Height") -or
        $headingRow.SelectNodes("./*[local-name()='PageHeaderIcon' or local-name()='Viewbox']").Count -ne 1 -or
        $headingRow.GetAttribute("Style") -cne "{StaticResource PageHeaderRowStyle}" -or
        $headingTitle.GetAttribute("Grid.Column") -cne "1" -or
        $headingTitle.GetAttribute("Style") -cne "{StaticResource PageHeaderTitleStyle}") {
        throw "People & rooms must align its wrapping title beside one shared 48-DIP 'people-rooms' family icon in the shared page header."
    }
    $navItem = [regex]::Match((Get-Content (Join-Path $appDirectory "MainWindow.xaml") -Raw),
        '(?s)<NavigationViewItem x:Name="PeopleRoomsNavItem".*?</NavigationViewItem>').Value
    if ($navItem -notmatch 'UriSource="ms-appx:///Assets/PageIcons/people-rooms-mono-48\.png"' -or
        $navItem -notmatch 'Style="\{ThemeResource SidebarPeopleRoomsIconStyle\}"' -or $navItem -match '<PathIcon\b') {
        throw "People & rooms navigation must use one theme-colored single-color 'people-rooms' family icon."
    }
    foreach ($section in @(
        @{ Name = "People"; Add = "AddPersonButton" },
        @{ Name = "Rooms"; Add = "AddRoomButton" }
    )) {
        $name = $section.Name
        $card = $peopleRoomsDocument.SelectSingleNode("//*[@*[local-name()='Name']='${name}TableBorder']")
        $empty = $card.SelectSingleNode(".//*[@*[local-name()='Name']='${name}EmptyState']")
        $headers = $card.SelectSingleNode(".//*[@*[local-name()='Name']='${name}ColumnHeaders']")
        $addButtons = @($peopleRoomsDocument.SelectNodes("//*[@Click='$($section.Add)_Click']"))
        if (-not $empty -or -not $headers -or
            $addButtons.Count -ne 1 -or $addButtons[0].GetAttribute("x:Name") -cne $section.Add -or
            $peopleRoomsCode -match "\b${name}TableBorder\.Visibility\s*=" -or
            $peopleRoomsCode -notmatch "${name}ColumnHeaders\.Visibility\s*=\s*${name}List\.Visibility\s*=") {
            throw "$name must retain its count and single guarded Add action when its rows are empty or unavailable."
        }
        # #551: header and row grids are measured separately, so they must share columns and container insets.
        $list = $card.SelectSingleNode(".//*[local-name()='ListView' and @*[local-name()='Name']='${name}List']")
        $row = $list.SelectSingleNode(".//*[local-name()='DataTemplate']/*[local-name()='Grid']")
        $headerColumns = @($headers.SelectNodes("./*[local-name()='Grid.ColumnDefinitions']/*") | ForEach-Object { $_.GetAttribute("Width") }) -join ","
        $rowColumns = @($row.SelectNodes("./*[local-name()='Grid.ColumnDefinitions']/*") | ForEach-Object { $_.GetAttribute("Width") }) -join ","
        $actionColumn = if ($name -eq "Rooms") { "3" } else { "4" }
        $rowAction = $row.SelectSingleNode("./*[local-name()='StackPanel' and @*[local-name()='Name']='RowActions']")
        $headerAction = $headers.SelectSingleNode("./*[local-name()='StackPanel' and @*[local-name()='Grid.Column']='$actionColumn']")
        $styleKey = [regex]::Match($list.GetAttribute("ItemContainerStyle"), '^\{StaticResource (\S+)\}$').Groups[1].Value
        $itemStyle = $peopleRoomsDocument.SelectSingleNode("//*[local-name()='Style' and @*[local-name()='Key']='$styleKey']")
        $setter = { param($property) $itemStyle.SelectSingleNode("./*[local-name()='Setter' and @Property='$property']").GetAttribute("Value") }
        $actionStyle = $peopleRoomsDocument.SelectSingleNode("//*[local-name()='Style' and @*[local-name()='Key']='PeopleRoomsActionsButtonStyle']")
        $actionMinHeight = $actionStyle.SelectSingleNode("./*[local-name()='Setter' and @Property='MinHeight']")
        $actionMargin = $actionStyle.SelectSingleNode("./*[local-name()='Setter' and @Property='Margin']").GetAttribute("Value")
        Assert-Equal $actionMargin "0,2,0,2" "$name Edit and Delete have 2-DIP top and bottom margins"
        $editStyle = $peopleRoomsDocument.SelectSingleNode("//*[local-name()='Style' and @*[local-name()='Key']='PeopleRoomsEditButtonStyle']")
        $deleteWidth = [double]$actionStyle.SelectSingleNode("./*[local-name()='Setter' and @Property='Width']").GetAttribute("Value")
        $editWidth = [double]$editStyle.SelectSingleNode("./*[local-name()='Setter' and @Property='Width']").GetAttribute("Value")
        if ($deleteWidth -le 0 -or $editWidth -ne 2 * $deleteWidth -or
            $editStyle.GetAttribute("BasedOn") -cne "{StaticResource PeopleRoomsActionsButtonStyle}") {
            throw "$name Edit must be exactly twice Delete's width while sharing its compact height."
        }
        foreach ($actionPanel in @($rowAction, $headerAction)) {
            $buttons = @($actionPanel.SelectNodes("./*[local-name()='Button']"))
            Assert-Equal @($buttons | ForEach-Object { $_.GetAttribute("Style") }) `
                @("{StaticResource PeopleRoomsEditButtonStyle}", "{StaticResource PeopleRoomsActionsButtonStyle}") `
                "$name row and header reserve the same double-width Edit and single-width Delete"
        }
        $verticalPadding = [double]$row.GetAttribute("Padding").Split(",")[1]
        if (-not $actionMinHeight -or [double]$row.GetAttribute("MinHeight") -gt 32 -or
            [double]$actionMinHeight.GetAttribute("Value") + 4 + 2 * $verticalPadding -gt 32 -or
            $row.HasAttribute("Height")) {
            throw "$name rows and their action buttons must fit the compact 32-DIP baseline without fixing height or clipping scaled text."
        }
        if ($headerColumns -cne $rowColumns -or $headers.GetAttribute("Padding").Split(",")[0] -cne $row.GetAttribute("Padding").Split(",")[0] -or
            -not $rowAction -or -not $headerAction -or $rowAction.GetAttribute("Grid.Column") -cne $actionColumn -or
            $headerAction.GetAttribute("Opacity") -cne "0" -or
            $headerAction.GetAttribute("AutomationProperties.AccessibilityView") -cne "Raw" -or
            $rowAction.SelectNodes("./*[local-name()='Button']").Count -ne 2 -or
            $headerAction.SelectNodes("./*[local-name()='Button' and @IsTabStop='False']").Count -ne 2 -or
            $rowAction.GetAttribute("Opacity") -cne "0" -or $rowAction.GetAttribute("IsHitTestVisible") -cne "False" -or
            $row.GetAttribute("PointerEntered") -cne "ManagedRow_PointerEntered" -or
            $row.GetAttribute("GotFocus") -cne "ManagedRow_FocusChanged" -or
            -not $itemStyle -or (& $setter HorizontalContentAlignment) -cne "Stretch" -or
            (& $setter Padding) -cne "0" -or (& $setter Margin) -cne "0") {
            throw "$name headers must share row columns and reserve two hover/focus action buttons in an uninset stretched row container."
        }
    }
    $roomActions = $peopleRoomsDocument.SelectSingleNode("//*[@*[local-name()='Name']='RoomsActions']")
    $roomButtons = @($roomActions.SelectNodes("./*[local-name()='Button']"))
    $pageStatus = $peopleRoomsDocument.SelectSingleNode("//*[@*[local-name()='Name']='PeopleRoomsStatusText']")
    $roomTable = $peopleRoomsDocument.SelectSingleNode("//*[@*[local-name()='Name']='RoomsTableBorder']")
    $peopleTable = $peopleRoomsDocument.SelectSingleNode("//*[@*[local-name()='Name']='PeopleTableBorder']")
    if ($roomButtons.Count -ne 2 -or $roomButtons[0].GetAttribute("x:Name") -cne "ViewRoomMapButton" -or
        $roomButtons[1].GetAttribute("x:Name") -cne "AddRoomButton" -or
        $roomTable.OuterXml -match 'RespondedCountText|HasOverviewResponse|Responding devices' -or
        $peopleTable.OuterXml -notmatch 'Who is online' -or $peopleTable.OuterXml -notmatch 'OverviewStatusText' -or
        $peopleTable.OuterXml -notmatch 'PeopleStrip' -or
        $peopleRoomsDocument.SelectNodes("//*[@*[local-name()='Name']='PeopleStatusText' or @*[local-name()='Name']='RoomsStatusText']").Count -ne 0 -or
        -not $pageStatus -or $pageStatus.GetAttribute("TextWrapping") -cne "Wrap" -or
        $peopleRoomsCode -notmatch 'actions\.Opacity = active \? 1 : 0' -or
        $peopleRoomsCode -notmatch '_hoveredDeletes\.Contains\(delete\).*IsWithin\(focused, delete\)' -or
        $peopleRoomsCode -notmatch 'name\.Foreground = count\.Foreground = delete\.Foreground' -or
        $peopleRoomsCode -notmatch 'name\.TextDecorations = count\.TextDecorations' -or
        $peopleRoomsCode -notmatch 'highContrast \? "HighContrast" : ActualTheme\.ToString\(\)' -or
        $peopleRoomsCode -notmatch 'resources\["PeopleRoomsDeleteForegroundBrush"\]' -or
        $peopleRoomsCode -notmatch 'row\.Background = !highContrast && ActualTheme == ElementTheme\.Dark' -or
        $peopleRoomsCode -notmatch '(?s)if \(!highContrast && ActualTheme == ElementTheme\.Dark\s*&& row\.FindName\("RowResponseShade"\) is Border responseShade\)\s*responseShade\.Opacity = 0\.10;' -or
        $peopleRoomsCode -notmatch 'foreach \(var shade in _responseShades\) shade\.Opacity = highContrast \? 0 : 0\.18;' -or
        $peopleRoomsCode -notmatch '(?s)else\s*\{\s*row\.Background = \(Brush\)Resources\["PeopleRoomsRowBackgroundBrush"\]' -or
        $peopleRoomsCode -notmatch 'FocusManager\.GetFocusedElement' -or
        $peopleRoomsCode -match 'MenuFlyout') {
        throw "People & rooms must keep the agreed people evidence, focusable target-aware actions, single error notice and room-map header action without room status."
    }
    $peopleRoomsStatusSetter = [regex]::Match($peopleRoomsCode, 'internal string Status\s*\{[\s\S]*?\n    \}').Value
    $mainWindowCode = (Get-ChildItem -LiteralPath $appDirectory -Filter "MainWindow*.cs" | ForEach-Object { Get-Content $_.FullName -Raw }) -join "`n"
    if ($peopleRoomsStatusSetter -notmatch 'Visibility\.Collapsed' -or
        $mainWindowCode -match 'SetPeopleRoomsStatus\("People and rooms (saved|are saved (locally|with the local device inventory))\.' -or
        $mainWindowCode -notmatch 'PeopleRoomsPage\.Status = string\.Empty;') {
        throw "People & rooms must omit the storage notice and collapse empty status lines while keeping save and error feedback."
    }
    $settings = [xml](Get-Content (Join-Path $appDirectory "Views\SettingsPageView.xaml") -Raw)
    $settingsPage = $settings.SelectSingleNode("//*[@*[local-name()='Name']='SettingsPage']")
    $settingsScroll = $settings.SelectSingleNode("//*[@*[local-name()='Name']='SettingsScroll']")
    if (-not $settingsPage -or $settingsPage.LocalName -cne "Grid" -or -not $settingsScroll -or
        $settingsScroll.GetAttribute("AutomationProperties.AutomationId") -cne "SettingsPage") {
        throw "Settings must keep its fixed page grid for header visibility and expose the body ScrollViewer as the SettingsPage automation peer."
    }
    $cards = $settings.SelectSingleNode("//*[@*[local-name()='Name']='SettingsCards']")
    if (-not $cards -or [double]$cards.GetAttribute("Spacing") -lt 4 -or [double]$cards.GetAttribute("Spacing") -gt 6) {
        throw "Settings cards must form one compact stack with 4-6 DIP gaps."
    }
    foreach ($styleName in @("SettingsSectionStyle", "SettingsNavigationCardStyle")) {
        $style = $settings.SelectSingleNode("//*[@*[local-name()='Key']='$styleName']")
        if (-not $style -or
            $style.SelectSingleNode("./*[local-name()='Setter' and @Property='MinHeight']").GetAttribute("Value") -cne "68" -or
            $style.SelectSingleNode("./*[local-name()='Setter' and (@Property='Height' or @Property='Template')]")) {
            throw "$styleName must retain its native template and a growing 68-DIP minimum, not a fixed height."
        }
    }
    $headingBandStyle = $settings.SelectSingleNode("//*[@*[local-name()='Key']='SettingsCardHeadingBandStyle']")
    if (-not $headingBandStyle -or
        $headingBandStyle.GetAttribute("BasedOn") -cne "{StaticResource CardHeadingBandStyle}" -or
        $headingBandStyle.SelectSingleNode("./*[local-name()='Setter' and @Property='Margin']").GetAttribute("Value") -cne "0" -or
        $headingBandStyle.SelectSingleNode("./*[local-name()='Setter' and @Property='Background']").GetAttribute("Value") -cne "Transparent" -or
        $headingBandStyle.SelectSingleNode("./*[local-name()='Setter' and @Property='BorderThickness']").GetAttribute("Value") -cne "0") {
        throw "Settings card headings must inherit the shared H4 heading without the scanner-card offset or a shaded band that leaves the native chevron outside it."
    }
    $navigationCardPadding = $settings.SelectSingleNode(
        "//*[@*[local-name()='Key']='SettingsNavigationCardStyle']/*[local-name()='Setter' and @Property='Padding']")
    if (-not $navigationCardPadding -or $navigationCardPadding.GetAttribute("Value") -cne "16,0,8,0") {
        throw "The About card must keep the Expander header's 16-DIP inset so all Settings titles share one column."
    }
    foreach ($entry in @(
        @{ Id = "AppearanceSection"; Type = "Expander"; Summary = "AppearanceSummary"; Heading = "AppearanceSettingsHeading" },
        @{ Id = "DevicesSection"; Type = "Expander"; Summary = "DevicesSummary"; Heading = "DevicesSettingsHeading" },
        @{ Id = "ScheduledScansSection"; Type = "Expander"; Summary = "ScheduledScansSummary"; Heading = "ScheduledScansHeading" },
        @{ Id = "AboutSettingsButton"; Type = "Button"; Summary = "AboutSummary"; Heading = "AboutSettingsHeading" }
    )) {
        $card = $cards.SelectSingleNode(".//*[@*[local-name()='Name']='$($entry.Id)']")
        $band = $card.SelectSingleNode(".//*[local-name()='Border' and @Style='{StaticResource SettingsCardHeadingBandStyle}']")
        $row = if ($band) { $band.SelectSingleNode("./*[local-name()='Grid' and @Style='{StaticResource CardHeadingRowStyle}']") }
        $icon = if ($row) { $row.SelectSingleNode(".//*[local-name()='FontIcon' and @Style='{StaticResource CardHeadingIconStyle}']") }
        $title = if ($row) { $row.SelectSingleNode(".//*[@*[local-name()='Name']='$($entry.Heading)' and @Style='{StaticResource CardHeadingTextStyle}']") }
        $summary = if ($row) { $row.SelectSingleNode(".//*[@*[local-name()='Name']='$($entry.Summary)' and @Style='{StaticResource SettingsCardSummaryStyle}']") }
        if ($card.LocalName -cne $entry.Type -or -not $band -or -not $row -or -not $icon -or
            -not $icon.GetAttribute("Glyph") -or -not $title -or -not $summary -or
            $title.HasAttribute("FontSize") -or $title.HasAttribute("FontWeight") -or $title.HasAttribute("Foreground")) {
            throw "$($entry.Id) must preserve its native interaction and use the shared H4 icon, band and styled heading."
        }
    }
    $aboutRow = $cards.SelectSingleNode("./*[local-name()='Grid' and @*[local-name()='Name']='AboutSettingsRow']")
    $settingsUpdate = $aboutRow.SelectSingleNode("./*[local-name()='Button' and @*[local-name()='Name']='SettingsUpdateNowButton']")
    $aboutButton = $aboutRow.SelectSingleNode("./*[local-name()='Button' and @*[local-name()='Name']='AboutSettingsButton']")
    if (-not $aboutRow -or -not $aboutButton -or -not $settingsUpdate -or
        $aboutButton.ParentNode -ne $aboutRow -or $settingsUpdate.ParentNode -ne $aboutRow) {
        throw "Settings Update now must remain a sibling action, not a nested About row control."
    }
    if ($settingsUpdate.GetAttribute("Content") -cne "Download update" -or
        $settingsUpdate.GetAttribute("Click") -cne "SettingsUpdateNowButton_Click") {
        throw "Settings must expose the explicit shared download/restart action."
    }
    if ($aboutRow.SelectSingleNode("./*[local-name()='Grid.ColumnDefinitions']") -or
        $settingsUpdate.HasAttribute("Grid.Column") -or
        $settingsUpdate.GetAttribute("HorizontalAlignment") -cne "Right" -or
        $settingsUpdate.GetAttribute("Margin") -cne "0,0,48,0" -or
        $settingsUpdate.GetAttribute("SizeChanged") -cne "SettingsUpdateNowButton_SizeChanged" -or
        -not $aboutButton.SelectSingleNode(".//*[local-name()='StackPanel' and @*[local-name()='Name']='AboutSettingsText']")) {
        throw "Settings Update now must sit inside the full-width About card before its chevron, with the card text reserving its width."
    }
    $scheduled = $settings.SelectSingleNode("//*[@*[local-name()='Name']='ScheduledScansSection']")
    $monitorSwitch = $scheduled.SelectSingleNode(".//*[@*[local-name()='Name']='NetworkMonitoringSwitch']")
    $monitorDisclosure = $scheduled.SelectSingleNode(".//*[@*[local-name()='Name']='NetworkMonitoringDisclosure']")
    $monitorStatus = $scheduled.SelectSingleNode(".//*[@*[local-name()='Name']='NetworkMonitorStatusText']")
    if (-not $monitorSwitch -or -not $monitorDisclosure -or -not $monitorStatus -or
        $monitorSwitch.GetAttribute("Header") -cne "Monitor network health" -or
        $monitorSwitch.GetAttribute("AutomationProperties.Name") -cne "Monitor network health" -or
        $monitorDisclosure.GetAttribute("TextWrapping") -cne "Wrap" -or
        $monitorStatus.GetAttribute("AutomationProperties.LiveSetting") -cne "Polite") {
        throw "Background activity must group an accessible monitoring toggle, disclosure and polite status with scheduled scans."
    }
    $closeSource = Get-Content (Join-Path $appDirectory "MainWindow.xaml.cs") -Raw
    if ($closeSource -notmatch '(?s)await ToolsPage\.StopForWindowCloseAsync\(\);\s*await _pendingSpeedHistory;\s*await TryInstallScheduledUpdateOnCloseAsync\(\);' -or
        $closeSource -notmatch '(?s)finally\s*\{\s*_updateCloseScheduler\?\.Dispose\(\);\s*StopUpdates\(\);') {
        throw "Postponed update handoff must run after existing activity shutdown and before the final close cleanup."
    }
    $shellDocument = [xml](Get-Content (Join-Path $appDirectory "MainWindow.xaml") -Raw)
    $rootGrid = $shellDocument.SelectSingleNode("//*[@*[local-name()='Name']='RootGrid']")
    $ribbonArea = $shellDocument.SelectSingleNode("//*[@*[local-name()='Name']='BuildRibbonArea']")
    $navigation = $shellDocument.SelectSingleNode("//*[@*[local-name()='Name']='MainNavigation']")
    $toolsItem = $navigation.SelectSingleNode(".//*[@*[local-name()='Name']='ToolsNavItem']")
    $deviceReviewItem = $navigation.SelectSingleNode(".//*[@*[local-name()='Name']='DevicesNavItem']/*[local-name()='NavigationViewItem.MenuItems']/*[local-name()='NavigationViewItem' and @Tag='DeviceReview' and @Content='Know your devices']")
    $toolSubtabs = @($toolsItem.SelectNodes("./*[local-name()='NavigationViewItem.MenuItems']/*[local-name()='NavigationViewItem']") |
        ForEach-Object { "$($_.GetAttribute('Content'))=$($_.GetAttribute('Tag'))" })
    $shellCode = Get-Content (Join-Path $appDirectory "MainWindow.xaml.cs") -Raw
    if (($toolSubtabs -join ";") -cne ("SQL editor=Tool:SqlEditor;Import from Fing=Tool:FingImport;Speed test=Tool:SpeedTest;" +
            "Database backups=Tool:DatabaseBackups;Route map=Tool:RouteMap") -or
        -not $navigation.SelectSingleNode(".//*[@*[local-name()='Name']='PeopleRoomsNavItem']/*[local-name()='NavigationViewItem.MenuItems']/*[local-name()='NavigationViewItem' and @Tag='RoomMap' and @Content='Room map']") -or
        $toolsItem.ParentNode.LocalName -cne "NavigationView.MenuItems" -or
        $navigation.SelectSingleNode("./*[local-name()='NavigationView.FooterMenuItems']") -or
        -not $deviceReviewItem -or
        @($navigation.SelectNodes(".//*[local-name()='NavigationViewItem.MenuItems']")).Count -ne 4 -or
        $shellCode -notmatch 'OpenRoomMap\(RoomMapOrigin\.PeopleRooms\)' -or
        $shellCode -notmatch 'PeopleRoomsNavItem\.IsExpanded = peopleRoomsLocation' -or
        $shellCode -notmatch 'ToolsNavItem\.IsExpanded = IsToolsLocation') {
        throw "Tools must expose its five native tools; Room map and Know your devices must be under their respective parents."
    }
    if ($deviceReviewItem.SelectSingleNode("./*[local-name()='NavigationViewItem.Icon']") -or
        -not $deviceReviewItem.SelectSingleNode("./*[local-name()='NavigationViewItem.ContentTemplate']//*[local-name()='TextBlock' and @TextWrapping='Wrap']")) {
        throw "The Know your devices sub-item must align with other sub-item labels and let its full label wrap in a narrow pane."
    }
    $parentHeight = $navigation.SelectSingleNode("./*[local-name()='NavigationView.Resources']//*[@*[local-name()='Key']='NavigationViewItemOnLeftMinHeight']")
    $parentMargin = $navigation.SelectSingleNode("./*[local-name()='NavigationView.Resources']//*[@*[local-name()='Key']='NavigationViewItemMargin']")
    if ([double]$parentHeight.InnerText -ne 40 -or $parentMargin.InnerText -cne '4,2') {
        throw "Sidebar parent rows must retain their 40-DIP minimum and existing margins."
    }
    foreach ($subItem in @($navigation.SelectNodes(".//*[local-name()='NavigationViewItem.MenuItems']/*[local-name()='NavigationViewItem']"))) {
        $height = $subItem.SelectSingleNode(".//*[@*[local-name()='Key']='NavigationViewItemOnLeftMinHeight']")
        $buttonMargin = $subItem.SelectSingleNode(".//*[@*[local-name()='Key']='NavigationViewItemButtonMargin']")
        $itemMargin = $subItem.SelectSingleNode(".//*[@*[local-name()='Key']='NavigationViewItemMargin']")
        $contentMargin = $subItem.SelectSingleNode(".//*[@*[local-name()='Key']='NavigationViewItemContentPresenterMargin']")
        $indicatorWidth = $subItem.SelectSingleNode(".//*[@*[local-name()='Key']='NavigationViewSelectionIndicatorWidth']")
        $indicatorHeight = $subItem.SelectSingleNode(".//*[@*[local-name()='Key']='NavigationViewSelectionIndicatorHeight']")
        $indicatorRadius = $subItem.SelectSingleNode(".//*[@*[local-name()='Key']='NavigationViewSelectionIndicatorRadius']")
        $labelOffset = if ($contentMargin -and $contentMargin.InnerText -match '^(-?\d+(?:\.\d+)?),-1,') { [double]$Matches[1] } else { $null }
        if (-not $height -or [double]$height.InnerText -ne 28 -or
            -not $buttonMargin -or $buttonMargin.InnerText -cne '4,0' -or
            -not $itemMargin -or $itemMargin.InnerText -cne '4,0' -or
            $null -eq $labelOffset -or
            -not $indicatorWidth -or -not $indicatorHeight -or -not $indicatorRadius -or
            [double]$indicatorRadius.InnerText * 2 -lt [double]$indicatorWidth.InnerText -or
            [double]$indicatorHeight.InnerText -ge 28 -or
            $labelOffset -lt [double]$indicatorWidth.InnerText + 4 -or
            $subItem.HasAttribute('Height')) {
            throw "Sidebar sub-item '$($subItem.GetAttribute('Content'))' must use a 28-DIP minimum, a rounded capsule selection indicator with its label clear of it, and no vertical item/presenter margins or fixed height."
        }
    }
    $networkItem = $navigation.SelectSingleNode(".//*[@*[local-name()='Name']='NetworkNavItem']")
    $networkSubtabs = @($networkItem.SelectNodes("./*[local-name()='NavigationViewItem.MenuItems']/*") |
        ForEach-Object { "$($_.GetAttribute('Content'))=$($_.GetAttribute('Tag'))" })
    if (($networkSubtabs -join ";") -cne "Health=Tool:NetworkHealth;Activity=NetworkActivity;Service status=Tool:ServiceStatus" -or
        $shellCode -notmatch 'NetworkNavItem\.IsExpanded = networkLocation' -or
        $shellCode -notmatch 'NetworkActivityPage.SetActivityActive\(page == NetworkActivityPage\)') {
        throw "Network must show Health, Activity and Service status, preserving their destinations, contextual expansion and Activity-only loading."
    }
    if ($ribbonArea.ParentNode -ne $rootGrid -or $navigation.ParentNode -ne $rootGrid -or
        $rootGrid.LastChild -ne $ribbonArea) {
        throw "The build ribbon must overlay navigation as a root sibling, outside the shared header layout."
    }
    $ribbon = $ribbonArea.SelectSingleNode(".//*[@*[local-name()='Name']='BuildRibbon']")
    if ($ribbon.GetAttribute("UseSystemFocusVisuals") -cne "False" -or
        $ribbon.GetAttribute("GotFocus") -cne "BuildRibbon_FocusChanged" -or
        $ribbon.GetAttribute("LostFocus") -cne "BuildRibbon_FocusChanged") {
        throw "The ribbon must use an in-button focus border rather than an unclipped native focus adorner."
    }
    $scanHeader = $shellDocument.SelectSingleNode("//*[@*[local-name()='Name']='ScanHeader']")
    $scanSource = Get-Content (Join-Path $appDirectory "MainWindow.Scan.cs") -Raw
    if ($scanSource -notmatch 'await SaveCompletedScanAsync\([^;]+\);\s*_scanMessage = null;' -or
        $scanSource -match 'Complete in ' -or
        $scanSource -notmatch 'new\[\] \{ IsScanProgressShown \? null : _scanMessage, _snapshotError, _inventoryError, _backupError, _discoveryMessage, _windowsNotificationMessage, targetWarning \}' -or
        $scanSource -notmatch 'ScanMessages\.Visibility = ScanMessages.IsOpen \? Visibility\.Visible : Visibility\.Collapsed;') {
        throw "Scan success must clear only its own message, retain independent errors/warnings, and collapse unused messages."
    }
    if ($scanHeader) { throw 'The old shared scan header must be removed.' }
    $messages = $shellDocument.SelectSingleNode("//*[@*[local-name()='Name']='ScanMessages']")
    if ($messages.LocalName -cne 'InfoBar' -or $messages.GetAttribute("IsOpen") -cne "False" -or
        $messages.GetAttribute("Grid.Row") -cne "1" -or
        $messages.ParentNode.SelectSingleNode("./*[local-name()='Grid.RowDefinitions']/*[1]").GetAttribute("Height") -cne "*") {
        throw 'Scan notices must use a closed-by-default footer InfoBar, leaving pages to start with their own icon/title.'
    }
    $titleBar = $shellDocument.SelectSingleNode("//*[@*[local-name()='Name']='AppTitleBar']")
    foreach ($id in @("NetworkMonitorIndicator", "ScanButton", "ScanNetworkMenuButton")) {
        if (-not $titleBar.SelectSingleNode(".//*[@*[local-name()='Name']='$id']")) {
            throw "Global scan control '$id' must be in the title bar."
        }
    }
    $flyout = $titleBar.SelectSingleNode(".//*[local-name()='Flyout']")
    foreach ($id in @('NetworkPicker', 'ScanFreshnessText')) {
        if (-not $flyout.SelectSingleNode(".//*[@*[local-name()='Name']='$id']")) {
            throw "Scan context '$id' must remain reachable through the title-bar menu."
        }
    }
    $progress = $shellDocument.SelectSingleNode("//*[@*[local-name()='Name']='ScanProgressBar']")
    if ($progress.LocalName -cne "ScanBorderProgressBar" -or $progress.HasAttribute("Opacity") -or
        $progress.GetAttribute("IsIndeterminate") -eq "True" -or
        $progress.GetAttribute("Height") -cne "Auto" -or
        $progress.GetAttribute("VerticalAlignment") -cne "Stretch") {
        throw "The rendered scan-border control must retain a visible determinate RangeValue peer without a second progress track."
    }
    $scan = $titleBar.SelectSingleNode(".//*[@*[local-name()='Name']='ScanButton']")
    $cancel = $titleBar.SelectSingleNode(".//*[@*[local-name()='Name']='CancelButton']")
    if (-not $scan -or -not $cancel -or $scan.ParentNode -ne $cancel.ParentNode -or
        $scan.ParentNode.LocalName -cne "Grid" -or $cancel.GetAttribute("AutomationProperties.Name") -cne "Cancel scan") {
        throw "Scan LAN and Cancel scan must occupy the same shared-header slot with their existing automation IDs."
    }
    $scanIcons = @($scan.SelectNodes(".//*[local-name()='FontIcon']"))
    $scanLabel = $scan.SelectSingleNode(".//*[local-name()='TextBlock']")
    if ($scan.GetAttribute("AutomationProperties.Name") -cne "Scan LAN" -or
        $scan.HasAttribute("Style") -or
        $scanIcons.Count -ne 1 -or $scanIcons[0].NextSibling -ne $scanLabel -or
        $scanLabel.GetAttribute("Text") -cne "Scan LAN" -or
        @($scanIcons | Where-Object { $_.GetAttribute("Glyph") -cne [string][char]0xE895 -or
            $_.GetAttribute("AutomationProperties.AccessibilityView") -cne "Raw" }).Count -ne 0 -or
        $scanIcons[0].HasAttribute("Foreground")) {
        throw "Scan LAN must keep the native neutral style and accessible label with one decorative refresh icon inheriting enabled and disabled foreground states."
    }
    $scanActions = $titleBar.SelectSingleNode(".//*[@*[local-name()='Name']='ScanActions']")
    $scanMenu = $titleBar.SelectSingleNode(".//*[@*[local-name()='Name']='ScanNetworkMenuButton']")
    Assert-Equal $scanActions.GetAttribute('Background') '{StaticResource ScanActionBackgroundBrush}' 'Opaque app-owned underlay protects disabled and stop states from artwork'
    Assert-Equal $scanMenu.GetAttribute('BorderThickness') '1,1,1,1' 'Dropdown retains an internal left divider'
    foreach ($state in @('PointerOver', 'Pressed')) {
        $borderResource = $scanActions.SelectSingleNode(".//*[local-name()='StaticResource' and @*[local-name()='Key']='ButtonBorderBrush$state']")
        Assert-Equal $borderResource.ResourceKey 'ScanActionBorderBrush' 'Hover and pressed retain the theme-tinted outline'
    }
    foreach ($action in @($scan, $cancel, $scanMenu)) {
        Assert-Equal $action.GetAttribute('Background') '{StaticResource ScanActionBackgroundBrush}' 'Scan segments share the opaque app-owned control palette'
        Assert-Equal $action.GetAttribute('BorderBrush') '{StaticResource ScanActionBorderBrush}' 'Scan outline and divider share the selected theme tint'
        Assert-Equal $action.GetAttribute('MinHeight') '32' 'Split-button segments keep aligned minimum heights'
    }
    foreach ($action in @($scan, $cancel)) {
        Assert-Equal $action.GetAttribute('FontWeight') 'SemiBold' 'Scan action text keeps its primary hierarchy'
    }
    $appearance = Get-Content (Join-Path $appDirectory 'MainWindow.Appearance.cs') -Raw
    if ($appearance -notmatch '(?s)Resources\["ScanActionBackgroundBrush"\]\)\.Color = highContrast \? background\s*: Color.FromArgb\(255, .*?palette.Control' -or
        $titleBar.SelectSingleNode(".//*[local-name()='SolidColorBrush' and @*[local-name()='Key']='ScanActionBackgroundBrush']").Color -ne
            '{ThemeResource SystemColorWindowColor}') {
        throw 'The scan surface must use an opaque selected control color and Windows system background in high contrast, not the translucent native control resource.'
    }
    if ($appearance -notmatch 'var accent = AppearancePalette.PrimaryColor\(_appearance\)' -or
        $appearance -notmatch '(?s)Resources\["ScanActionBorderBrush"\]\)\.Color = highContrast \? foreground\s*: Color.FromArgb\(160, border.R, border.G, border.B\)' -or
        $scan.GetAttribute('BorderThickness') -ne '1,1,0,1' -or
        $cancel.GetAttribute('BorderThickness') -ne '1,1,0,1') {
        throw 'The scan split-button must keep a light one-pixel theme-tinted outline and an opaque system foreground outline in high contrast.'
    }
    $sizer = $scan.ParentNode.SelectSingleNode("./*[@*[local-name()='Name']='ScanActionSizer']")
    if (-not $sizer -or $sizer.GetAttribute("Opacity") -cne "0" -or $sizer.GetAttribute("IsHitTestVisible") -cne "False" -or
        @($sizer.ChildNodes | Where-Object { $_.GetAttribute("AutomationProperties.AccessibilityView") -cne "Raw" }).Count -ne 0) {
        throw "The scan-action width sizer must stay invisible, non-interactive and absent from UI Automation."
    }
    $devicesDocument = [xml](Get-Content (Join-Path $appDirectory "Views\DevicesPageView.xaml") -Raw)
    $devicesCode = Get-Content (Join-Path $appDirectory "Views\DevicesPageView.xaml.cs") -Raw
    $deviceRowCode = Get-Content (Join-Path $PSScriptRoot "..\src\FingVibe.App\ScanResultRow.cs") -Raw
    $results = $devicesDocument.SelectSingleNode("//*[@*[local-name()='Name']='ResultsList']")
    $chevron = $results.SelectSingleNode(".//*[@*[local-name()='Name']='DeviceMacExpansionButton']")
    $expansionLines = $results.SelectSingleNode(".//*[@*[local-name()='Name']='DeviceMacExpansionLines']")
    if (-not $chevron -or -not $expansionLines -or
        $chevron.GetAttribute("Click") -cne "DeviceMacExpansionButton_Click" -or
        $chevron.GetAttribute("Visibility") -cne "{x:Bind HasEarlierMacAddresses, Mode=OneWay}" -or
        $expansionLines.LocalName -cne "ItemsControl" -or
        $results.GetAttribute("KeyDown") -cne "ResultsList_KeyDown" -or
        $devicesCode -notmatch 'HashSet<string> _expandedMacRows' -or
        $devicesCode -notmatch 'DeviceMacExpansionButton_Click' -or
        $devicesCode -notmatch 'ResultsList_KeyDown' -or
        $deviceRowCode -notmatch 'VisibleMacExpansionLines' -or
        $deviceRowCode -notmatch 'SearchExpandsMacAddresses') {
        throw "Devices must expose an in-row chevron, reusable MAC lines, remembered expansion state and hidden-search expansion without separate ListView items."
    }
    $nameColumns = @($chevron.ParentNode.SelectNodes("./*[local-name()='Grid.ColumnDefinitions']/*"))
    $deviceIcon = $chevron.ParentNode.SelectSingleNode("./*[@*[local-name()='Name']='DeviceIcon']")
    $deviceName = $chevron.ParentNode.SelectSingleNode(".//*[@*[local-name()='Name']='DeviceNameText']")
    if ($nameColumns.Count -ne 4 -or $nameColumns[0].GetAttribute("Width") -cne "16" -or
        $chevron.GetAttribute("Width") -cne "16" -or $chevron.GetAttribute("MinWidth") -cne "16" -or
        $chevron.GetAttribute("Height") -cne "24" -or $chevron.GetAttribute("MinHeight") -cne "24" -or
        $deviceIcon.GetAttribute("Grid.Column") -cne "1" -or
        $deviceIcon.GetAttribute("Margin") -cne "0" -or
        $chevron.ParentNode.GetAttribute("Margin") -cne "-8,0,12,0" -or
        $chevron.ParentNode.ParentNode.GetAttribute("Padding") -cne "{x:Bind local:DeviceColumnLayoutHelpers.RowPadding(Columns.RowVerticalPadding), Mode=OneWay}" -or
        $deviceName.ParentNode.GetAttribute("Grid.Column") -cne "2") {
        throw "Devices must reserve a 16-by-24-DIP chevron at a 4-DIP effective left inset with no extra icon gap, without changing the shared row padding or other columns."
    }
    $matchButton = $devicesDocument.SelectSingleNode("//*[@*[local-name()='Name']='DeviceMatchButton']")
    $matchTooltip = $matchButton.SelectSingleNode("./*[local-name()='ToolTipService.ToolTip']/*[local-name()='ToolTip']")
    if (-not $matchTooltip -or
        $matchButton.GetAttribute("AutomationProperties.HelpText") -cne "{x:Bind MatchSuggestionText, Mode=OneWay}" -or
        $matchTooltip.GetAttribute("AutomationProperties.AutomationId") -cne "DeviceMatchTooltip" -or
        $matchTooltip.GetAttribute("AutomationProperties.Name") -cne "{x:Bind MatchSuggestionText, Mode=OneWay}" -or
        $matchTooltip.GetAttribute("Content") -cne "{x:Bind MatchSuggestionText, Mode=OneWay}") {
        throw "Possible-match buttons must expose the full hover copy on an explicitly identified, named ToolTip peer."
    }
    $matchButtonEnter = $matchButton.GetAttribute("PointerEntered")
    $matchButtonExit = $matchButton.GetAttribute("PointerExited")
    if ($matchButtonEnter -cne "DeviceMatchButton_PointerEntered" -or
        $matchButtonExit -cne "DeviceMatchButton_PointerExited") {
        throw "Possible-match ToolTips must explicitly open and close with pointer entry and exit."
    }
    $serviceButton = $devicesDocument.SelectSingleNode("//*[@*[local-name()='Name']='ServiceDiscoveryButton']")
    $serviceCell = $serviceButton.ParentNode
    $servicePorts = $serviceCell.SelectSingleNode("./*[local-name()='ItemsControl']")
    if ($serviceCell.GetAttribute("Grid.Column") -cne "3" -or -not $servicePorts -or
        $servicePorts.GetAttribute("ItemsSource") -cne "{x:Bind OpenPortItems, Mode=OneWay}" -or
        $servicePorts.GetAttribute("HorizontalAlignment") -cne "Left" -or
        $serviceButton.GetAttribute("Grid.Column") -cne "1" -or $serviceButton.GetAttribute("HorizontalAlignment") -cne "Right" -or
        $serviceButton.GetAttribute("Visibility") -cne "{x:Bind HasLatestServiceDiscovery, Mode=OneWay}" -or
        $serviceButton.GetAttribute("AutomationProperties.AutomationId") -cne "ServiceDiscoveryButton" -or
        $serviceButton.GetAttribute("AutomationProperties.Name") -cne "{x:Bind ServiceDiscoveryName, Mode=OneWay}" -or
        $serviceButton.GetAttribute("AutomationProperties.HelpText") -cne "{x:Bind ServiceDiscoveryText, Mode=OneWay}" -or
        $serviceButton.GetAttribute("ToolTipService.ToolTip") -cne "{x:Bind ServiceDiscoveryText, Mode=OneWay}" -or
        $serviceButton.SelectSingleNode("./*[local-name()='FontIcon']").GetAttribute("Glyph") -cne [string][char]0xE95A) {
        throw "The Open ports cell must keep verified ports left-aligned and a named, right-aligned U+E95A service-discovery button for latest-scan advertisements."
    }
    $detailsDocument = [xml](Get-Content (Join-Path $appDirectory "Views\DeviceDetailsPageView.xaml") -Raw)
    foreach ($id in @("MergeMacCount", "MergeMacOtherHeading", "MergeMacOtherName", "MergeMacReason")) {
        $node = $detailsDocument.SelectSingleNode("//*[@*[local-name()='Name']='$id']")
        if ($node.LocalName -cne "TextBlock" -or $node.GetAttribute("AutomationProperties.AutomationId") -cne $id) {
            throw "Merge suggestion state '$id' must remain a separately addressable text peer."
        }
    }
    if ($devicesDocument.SelectSingleNode("//*[@*[local-name()='Name']='ScanButton']")) {
        throw "Devices must not duplicate the shared primary scan action."
    }
    $statusStyle = $devicesDocument.SelectSingleNode("//*[@*[local-name()='Key']='StatusFilterStyle']")
    if ($statusStyle.SelectSingleNode("./*[local-name()='Setter' and @Property='BorderThickness']").GetAttribute("Value") -cne "1" -or
        $statusStyle.SelectSingleNode("./*[local-name()='Setter' and @Property='BorderBrush']").GetAttribute("Value") -cne "{ThemeResource ControlStrongStrokeColorDefaultBrush}") {
        throw "Status needs a subtle neutral stroke, distinct from an applied value and native accent focus."
    }
    $toolsDocument = [System.Xml.XmlDocument]::new()
    $toolsDocument.Load((Join-Path $appDirectory "Tools\ToolsPage.xaml"))
    $toolsLandingContainer = $toolsDocument.SelectSingleNode(
        "//*[@*[local-name()='Name']='ToolsLandingContainer']")
    $toolsLandingScroll = $toolsDocument.SelectSingleNode(
        "//*[@*[local-name()='Name']='ToolsLanding']")
    if ($toolsLandingContainer.LocalName -cne "Grid" -or $toolsLandingScroll.LocalName -cne "ScrollViewer" -or
        $toolsLandingScroll.GetAttribute("AutomationProperties.AutomationId") -cne "ToolsLanding") {
        throw "Tools must keep its fixed landing grid while exposing the body ScrollViewer as the ToolsLanding automation and ScrollPattern peer."
    }
    $toolsPageTitle = $toolsDocument.SelectSingleNode(
        "//*[local-name()='TextBlock' and @AutomationProperties.AutomationId='ToolsPageTitle']")
    if (-not $toolsPageTitle -or $toolsPageTitle.GetAttribute("Text") -cne "Tools" -or
        $toolsPageTitle.GetAttribute("Style") -cne "{StaticResource PageHeaderTitleStyle}") {
        throw "The fixed Tools page title must retain its own automation identity, distinct from the Tools section heading."
    }
    $landing = $toolsDocument.SelectSingleNode("//*[@*[local-name()='Name']='ToolsLandingGrid']")
    $shortcuts = $toolsDocument.SelectSingleNode("//*[@*[local-name()='Name']='ToolsShortcutsGrid']")
    $separator = $toolsDocument.SelectSingleNode("//*[@*[local-name()='Name']='ToolsSectionSeparator']")
    $toolsHeading = $toolsDocument.SelectSingleNode("//*[@*[local-name()='Name']='ToolsSectionHeading']")
    $shortcutsHeading = $toolsDocument.SelectSingleNode("//*[@*[local-name()='Name']='ToolsShortcutsHeading']")
    $landingColumns = $landing.SelectNodes("./*[local-name()='Grid.ColumnDefinitions']/*")
    $cards = @($landing.SelectNodes("./*[local-name()='Button']")) + @($shortcuts.SelectNodes("./*[local-name()='Button']"))
    if ($landing.LocalName -cne "Grid" -or $landingColumns.Count -ne 2 -or
        @($landingColumns | Where-Object { $_.GetAttribute("Width") -cne "*" }).Count -ne 0 -or
        -not $separator -or -not [object]::ReferenceEquals($separator.PreviousSibling, $landing) -or
        -not [object]::ReferenceEquals($separator.NextSibling, $shortcutsHeading) -or
        -not [object]::ReferenceEquals($shortcutsHeading.NextSibling, $shortcuts)) {
        throw "Tools cards must share two equal-width grid columns, with a separator between native tools and shortcuts."
    }
    foreach ($section in @(
        @{ Heading = $toolsHeading; Text = "Tools"; Grid = $landing },
        @{ Heading = $shortcutsHeading; Text = "Pages in other sections"; Grid = $shortcuts }
    )) {
        $heading = $section.Heading
        if (-not $heading -or $heading.LocalName -cne "TextBlock" -or
            $heading.GetAttribute("Text") -cne $section.Text -or
            $heading.GetAttribute("TextWrapping") -cne "Wrap" -or
            $heading.GetAttribute("Style") -cne "{ThemeResource SubtitleTextBlockStyle}" -or
            $heading.GetAttribute("AutomationProperties.HeadingLevel") -cne "Level2" -or
            -not [object]::ReferenceEquals($heading.NextSibling, $section.Grid)) {
            throw "Each existing Tools card grid must follow its wrapping, theme-aware Level2 section heading without regrouping."
        }
    }
    Assert-Equal @($cards | ForEach-Object { $_.GetAttribute("x:Name") }) `
        @("SqlEditorCard", "FingImportCard", "SpeedTestCard", "DatabaseBackupsCard", "RouteMapCard",
          "RoomMapCard", "NetworkHealthShortcutCard", "ServiceStatusShortcutCard") `
        "Tools visual and keyboard row order"
    foreach ($card in $cards) {
        if ($card.GetAttribute("Grid.ColumnSpan") -notin @("", "1") -or
            @($card.SelectNodes(".//*[local-name()='TextBlock']") |
                Where-Object { $_.GetAttribute("TextWrapping") -cne "Wrap" }).Count -ne 0) {
            throw "Tools cards must keep one column each and wrap all labels, including open actions."
        }
        $cardChevrons = @($card.SelectNodes(
            ".//*[local-name()='FontIcon' and @Style='{StaticResource NavigationChevronIconStyle}']"))
        $embeddedArrows = @($card.SelectNodes(".//*[local-name()='TextBlock']") |
            Where-Object { $_.GetAttribute("Text").Contains([char]0x2192) })
        if ($cardChevrons.Count -ne 1 -or $embeddedArrows.Count -ne 0) {
            throw "$($card.GetAttribute('Name', 'http://schemas.microsoft.com/winfx/2006/xaml')) must use one separate trailing chevron."
        }
    }
    $overviewDocument = [System.Xml.XmlDocument]::new()
    $overviewDocument.Load((Join-Path $appDirectory "Views\OverviewPageView.xaml"))
    $overviewScroll = $overviewDocument.SelectSingleNode(
        "//*[local-name()='ScrollViewer' and @*[local-name()='Name']='OverviewPage']")
    Assert-Equal $overviewScroll.HorizontalScrollBarVisibility "Disabled" "Overview retains vertical-only scrolling"
    $pageScrollTargets = @(
        @{ Path = "Views\OverviewPageView.xaml"; Name = "OverviewPage" },
        @{ Path = "Views\NetworkPageView.xaml"; Name = "NetworkPage" },
        @{ Path = "Views\NetworkActivityPageView.xaml"; AutomationId = "NetworkActivityPage" },
        @{ Path = "Views\DevicesPageView.xaml"; Name = "ResultsList" },
        @{ Path = "Views\DeviceDetailsPageView.xaml"; Name = "DevicePage" },
        @{ Path = "Views\PeopleRoomsPageView.xaml"; Name = "PeopleRoomsPage" },
        @{ Path = "Views\PersonDetailsPageView.xaml"; Name = "PersonDetailPage" },
        @{ Path = "Views\RoomDetailsPageView.xaml"; Name = "RoomDetailPage" },
        @{ Path = "Views\RoomMapPageView.xaml"; Name = "RoomMapScroll" },
        @{ Path = "Views\SettingsPageView.xaml"; Name = "SettingsScroll" },
        @{ Path = "Views\PeoplePageView.xaml"; Name = "PeoplePage" },
        @{ Path = "Views\RoomsPageView.xaml"; Name = "RoomsPage" },
        @{ Path = "Tools\ToolsPage.xaml"; Name = "ToolsLanding" },
        @{ Path = "Tools\SqlEditorPage.xaml"; Name = "SqlPageScroll" },
        @{ Path = "Tools\FingImportPage.xaml"; Name = "ImportScroll" },
        @{ Path = "Tools\SpeedTestPage.xaml"; Name = "SpeedTestScroll" },
        @{ Path = "Tools\RouteMapPage.xaml"; Name = "RouteMapScroll" },
        @{ Path = "Tools\NetworkHealthPage.xaml"; Name = "NetworkHealthScroll" },
        @{ Path = "Tools\ServiceStatusPage.xaml"; Name = "ServiceStatusScroll" },
        @{ Path = "Tools\DatabaseBackupsPage.xaml"; Name = "BackupsScroll" },
        @{ Path = "Tools\AboutPage.xaml"; Name = "UpdatesScroll" }
    )
    foreach ($entry in $pageScrollTargets) {
        $document = [xml](Get-Content (Join-Path $appDirectory $entry.Path) -Raw)
        $target = if ($entry.Name) {
            $document.SelectSingleNode("//*[@*[local-name()='Name']='$($entry.Name)']")
        } else {
            $document.SelectSingleNode("//*[@*[local-name()='AutomationProperties.AutomationId']='$($entry.AutomationId)']")
        }
        $enabled = @($target.Attributes | Where-Object { $_.LocalName -ceq "PageScrollBehavior.IsEnabled" })
        if (-not $target -or $enabled.Count -ne 1 -or $enabled[0].Value -cne "True") {
            throw "$($entry.Path) must enable the shared page scrollbar behavior on its page body or generated list host."
        }
    }
    $componentScrollers = @(
        @{ Path = "Views\DeviceClassificationPicker.xaml"; Name = "PickerViewport" },
        @{ Path = "Views\PersonIconPicker.xaml"; Name = "PickerViewport" },
        @{ Path = "Views\DevicesPageView.xaml"; Name = "TableViewport" },
        @{ Path = "Views\DeviceDetailsPageView.xaml"; Name = "ActivityScroll" },
        @{ Path = "Views\DeviceDetailsPageView.xaml"; Name = "DeviceScanHistoryList" },
        @{ Path = "Views\NetworkActivityPageView.xaml"; Name = "NetworkActivityScroll" },
        @{ Path = "Views\PersonDetailsPageView.xaml"; Name = "EquipmentActivityScroll" },
        @{ Path = "Tools\NetworkHealthPage.xaml"; Name = "DiagramScroll" },
        @{ Path = "Tools\SqlEditorPage.xaml"; Name = "ResultScroll" }
    )
    foreach ($entry in $componentScrollers) {
        $document = [xml](Get-Content (Join-Path $appDirectory $entry.Path) -Raw)
        $target = $document.SelectSingleNode("//*[@*[local-name()='Name']='$($entry.Name)']")
        if (@($target.Attributes | Where-Object { $_.LocalName -ceq "PageScrollBehavior.IsEnabled" }).Count -ne 0) {
            throw "$($entry.Path) must not apply page scrollbar gutter behavior to component-local '$($entry.Name)'."
        }
    }
    $pageScrollCode = Get-Content (Join-Path $appDirectory "PageScrollBehavior.cs") -Raw
    if ($pageScrollCode -notmatch 'margin\.Right - 8' -or
        $pageScrollCode -notmatch 'scrollViewer\.ActualWidth < NarrowViewportThreshold \? 8 : 24' -or
        $pageScrollCode -notmatch 'originalPadding \+ gutterPadding' -or
        $pageScrollCode -notmatch 'Resources\[ThumbMinWidthResourceKey\] = 10d' -or
        $pageScrollCode -notmatch 'ReserveOwnedScrollViewer' -or
        $pageScrollCode -notmatch 'Name: "VerticalPanningThumb"' -or
        $pageScrollCode -notmatch 'indicator\.Width = 4' -or
        $pageScrollCode -notmatch 'root is ScrollContentPresenter') {
        throw "Shared page scrollbar behavior must reserve the Overview-sized gutter, widen native indicators and stop at nested scroll content."
    }
    $overviewCode = Get-Content (Join-Path $appDirectory "Views\OverviewPageView.xaml.cs") -Raw
    if ($overviewScroll.GetAttribute("Loaded") -or
        $overviewScroll.SelectSingleNode("./*[local-name()='ScrollViewer.Resources']") -or
        $overviewCode -match 'WidenVerticalScrollIndicator' -or
        $overviewCode -notmatch 'e.NewSize.Width - OverviewPage.Padding.Left - OverviewPage.Padding.Right < 720') {
        throw "Overview must use the shared scrollbar behavior and calculate compact cards from the padded viewport."
    }
    foreach ($click in @('ViewNetworkButton_Click', 'RetainedDevices_Click', 'ReviewUnlabeled_Click',
        'SpeedTest_Click', 'Devices_Click', 'People_Click', 'RoomMap_Click')) {
        $link = $overviewDocument.SelectSingleNode("//*[(local-name()='HyperlinkButton' or local-name()='Button') and @Click='$click']")
        if (-not $link -or $link.GetAttribute('Content').Contains([char]0x2192) -or
            @($link.SelectNodes(".//*[local-name()='TextBlock']") | Where-Object { $_.GetAttribute('Text').Contains([char]0x2192) }).Count) {
            throw "Overview must retain the $click secondary destination without an embedded arrow."
        }
    }
    # #688: content cards on the main pages start with the shared H4 card heading used by Device Details (#578).
    foreach ($page in @(
        @{ Path = "Views\NetworkPageView.xaml"; Headings = @("Connection details") },
        @{ Path = "Views\NetworkActivityPageView.xaml"; Headings = @("Device activity", "Interval evidence") },
        @{ Path = "Views\PeopleRoomsPageView.xaml"; Headings = @("Rooms", "People") },
        @{ Path = "Views\PersonDetailsPageView.xaml"; Headings = @("Equipment activity") },
        @{ Path = "Views\RoomDetailsPageView.xaml"; Headings = @("Assigned devices") }
    )) {
        $document = [System.Xml.XmlDocument]::new()
        $document.Load((Join-Path $appDirectory $page.Path))
        $bands = @($document.SelectNodes("//*[local-name()='Border' and @Style='{StaticResource CardHeadingBandStyle}']"))
        $titles = @()
        foreach ($band in $bands) {
            $card = $band.ParentNode.ParentNode
            $first = $card.SelectSingleNode("./*/*[not(contains(local-name(), '.'))]")
            $icon = $band.SelectSingleNode(".//*[local-name()='FontIcon' and @Style='{StaticResource CardHeadingIconStyle}']")
            $title = $band.SelectSingleNode(".//*[local-name()='TextBlock' and @Style='{StaticResource CardHeadingTextStyle}']")
            if ($card.GetAttribute("Style") -cne "{StaticResource ScannerSummaryCardStyle}" -or $first -ne $band -or
                -not $icon -or -not $icon.GetAttribute("Glyph") -or -not $title -or
                $title.HasAttribute("FontSize") -or $title.HasAttribute("FontWeight") -or $title.HasAttribute("Foreground")) {
                throw "$($page.Path) card headings must start their card with one shared band holding an icon and styled heading."
            }
            # Zero-padding table cards keep the band flush and the 12-DIP inset shared with their column headers.
            $zeroPadding = $card.GetAttribute("Padding") -eq "0"
            if (($zeroPadding -and ($band.GetAttribute("Margin") -cne "0" -or $band.GetAttribute("Padding") -cne "12,10")) -or
                (-not $zeroPadding -and ($band.HasAttribute("Margin") -or $band.HasAttribute("Padding")))) {
                throw "$($page.Path) heading bands may only override their insets inside zero-padding table cards."
            }
            $titles += if ($title.HasAttribute("x:Name")) { $title.GetAttribute("x:Name") } else { $title.GetAttribute("Text") }
        }
        if (($titles -join "|") -cne ($page.Headings -join "|")) {
            throw "$($page.Path) must use the shared card heading for exactly: $($page.Headings -join ', '); found $($titles -join ', ')."
        }
    }
    # #780: the Network section links keep their text and accessible name, and add one decorative chevron that UI
    # Automation skips; the visible text still names the destination.
    $networkLinkDocument = [System.Xml.XmlDocument]::new()
    $networkLinkDocument.Load((Join-Path $appDirectory "Views\NetworkPageView.xaml"))
    $chevronStyle = $networkLinkDocument.SelectSingleNode("//*[local-name()='Style' and @*[local-name()='Key']='NetworkSectionLinkChevronStyle']")
    if (-not $chevronStyle -or -not $chevronStyle.SelectSingleNode("./*[@Property='AutomationProperties.AccessibilityView' and @Value='Raw']")) {
        throw "Network section link chevrons must be hidden from UI Automation."
    }
    foreach ($networkLink in @(
        @{ Id = "OpenNetworkHealthButton"; Text = "Open network health" },
        @{ Id = "OpenNetworkActivityButton"; Text = "View network activity" },
        @{ Id = "OpenServiceStatusButton"; Text = "Open service status" }
    )) {
        $linkNode = $networkLinkDocument.SelectSingleNode("//*[@*[local-name()='Name']='$($networkLink.Id)']")
        $icons = @(); $texts = @()
        if ($linkNode) {
            $icons = @($linkNode.SelectNodes(".//*[local-name()='FontIcon']"))
            $texts = @($linkNode.SelectNodes(".//*[local-name()='TextBlock']"))
        }
        if (-not $linkNode -or $linkNode.LocalName -cne "HyperlinkButton" -or
            $linkNode.GetAttribute("AutomationProperties.Name") -cne $networkLink.Text -or
            $texts.Count -ne 1 -or $texts[0].GetAttribute("Text") -cne $networkLink.Text -or
            $icons.Count -ne 1 -or $icons[0].GetAttribute("Style") -cne "{StaticResource NetworkSectionLinkChevronStyle}") {
            throw "$($networkLink.Id) must be a text link named '$($networkLink.Text)' with one decorative chevron."
        }
    }
    foreach ($link in @(
        @{ Path = "Views\DeviceDetailsPageView.xaml"; Id = "DeviceViewHistory" }
    )) {
        $linkDocument = [System.Xml.XmlDocument]::new()
        $linkDocument.Load((Join-Path $appDirectory $link.Path))
        $linkNode = $linkDocument.SelectSingleNode(
            "//*[@*[local-name()='Name']='$($link.Id)' or @AutomationProperties.AutomationId='$($link.Id)']")
        if (-not $linkNode -or $linkNode.LocalName -cne "HyperlinkButton" -or
            [string]::IsNullOrWhiteSpace($linkNode.GetAttribute("AutomationProperties.Name"))) {
            throw "$($link.Id) must remain a text-style internal navigation link with its accessible name."
        }
        if ($linkNode.SelectNodes(".//*[local-name()='FontIcon']").Count -ne 0 -or
            $linkNode.GetAttribute("Content").Contains([char]0x203A) -or
            $linkNode.GetAttribute("Content").Contains([char]0x2192)) {
            throw "$($link.Id) must not add a decorative chevron or embedded arrow to internal-link text."
        }
    }
    $aboutDocument = [System.Xml.XmlDocument]::new()
    $aboutDocument.Load((Join-Path $appDirectory "Tools\AboutPage.xaml"))
    $scheduledStatus = $aboutDocument.SelectSingleNode(
        "//*[@*[local-name()='Name']='UpdateScheduledStatus']")
    $splitUpdate = $aboutDocument.SelectSingleNode(
        "//*[local-name()='SplitButton' and @*[local-name()='Name']='InstallUpdateButton']")
    $cancelScheduled = $splitUpdate.SelectSingleNode(
        ".//*[local-name()='MenuFlyoutItem' and @*[local-name()='Name']='CancelScheduledUpdateMenuItem']")
    $scheduleUpdate = $splitUpdate.SelectSingleNode(
        ".//*[local-name()='MenuFlyoutItem' and @*[local-name()='Name']='ScheduleUpdateMenuItem']")
    if (-not $scheduledStatus -or $scheduledStatus.GetAttribute("AutomationProperties.LiveSetting") -cne "Polite" -or
        $scheduledStatus.GetAttribute("Visibility") -cne "Collapsed" -or -not $cancelScheduled -or
        $cancelScheduled.GetAttribute("Click") -cne "CancelScheduledUpdate_Click" -or
        $cancelScheduled.GetAttribute("Visibility") -cne "Collapsed") {
        throw "About must expose a polite scheduled-update line and a cancel item in its split-button menu."
    }
    if (-not $splitUpdate -or $splitUpdate.GetAttribute("Content") -cne "Restart & update" -or
        -not $scheduleUpdate -or $scheduleUpdate.GetAttribute("Click") -cne "ScheduleUpdate_Click") {
        throw "Verified updates must use a Restart & update split button with inline scheduling choices."
    }
    $aboutUpdates = Get-Content (Join-Path $appDirectory "Tools\AboutPage.Updates.cs") -Raw
    if ($aboutUpdates.Contains("UpdateInstallConfirmationDialog")) {
        throw "Update timing must not open the removed confirmation popup."
    }
    $buildDetails = $aboutDocument.SelectSingleNode(
        "//*[local-name()='Expander' and @*[local-name()='Name']='BuildDetailsExpander']")
    if (-not $buildDetails -or $buildDetails.GetAttribute("IsExpanded") -cne "False") {
        throw "Build details must be collapsed initially."
    }
    foreach ($id in @("BuildTimestampText", "CommitText", "PullRequestLink", "BuildLink")) {
        if (-not $buildDetails.SelectSingleNode(".//*[@*[local-name()='Name']='$id']")) {
            throw "$id must be progressively disclosed under Build details."
        }
    }
    $browserLinks = @($aboutDocument.SelectNodes(
        "//*[local-name()='HyperlinkButton' and contains(@AutomationProperties.Name,'opens in browser')]"))
    if ($browserLinks.Count -ne 7) { throw "About must retain all seven browser destinations." }
    foreach ($link in $browserLinks) {
        $externalIcons = @($link.SelectNodes(
            ".//*[local-name()='FontIcon' and @Style='{StaticResource ExternalLinkIconStyle}']"))
        $embeddedArrows = @($link.SelectNodes(".//*[local-name()='TextBlock']") |
            Where-Object { $_.GetAttribute("Text").Contains([char]0x2197) })
        if ($externalIcons.Count -ne 1 -or $embeddedArrows.Count -ne 0) {
            throw "About browser links must use one separate external-link icon."
        }
    }
    $updateItems = @($aboutDocument.SelectSingleNode("//*[@*[local-name()='Name']='InstallUpdateButton']").ParentNode.ChildNodes |
        Where-Object { $_.NodeType -eq 'Element' } | ForEach-Object { $_.GetAttribute("Name", "http://schemas.microsoft.com/winfx/2006/xaml") })
    $notesExpander = $aboutDocument.SelectSingleNode("//*[@*[local-name()='Name']='ReleaseNotesExpander']")
    if ([Array]::IndexOf($updateItems, "ReleaseNotesExpander") -ne [Array]::IndexOf($updateItems, "InstallUpdateButton") + 1 -or
        [Array]::IndexOf($updateItems, "ReleaseNotesFallbackLink") -ne [Array]::IndexOf($updateItems, "ReleaseNotesExpander") + 1 -or
        $notesExpander.GetAttribute("IsExpanded") -cne "False" -or
        $notesExpander.SelectSingleNode(".//*[local-name()='ScrollViewer' or local-name()='WebView2' or local-name()='RichTextBlock' or local-name()='Hyperlink']") -or
        @($notesExpander.SelectNodes(".//*[local-name()='HyperlinkButton']")).Count -ne 1) {
        throw "Release notes must be a collapsed expander below Update now, using page scrolling, plain text and one explicit GitHub link."
    }
    # #689: content cards on the tool pages start with the shared H4 card heading used by Device Details (#578).
    # Speed test (#776) uses a gauge-first layout without card headings; SpeedTest.Ui.Tests.ps1 owns its structure.
    foreach ($toolPage in @(
        @{ Path = "Tools\NetworkHealthPage.xaml"; Headings = @("Network path and status", "Background monitoring") },
        @{ Path = "Tools\FingImportPage.xaml"; Headings = @("1   Choose a file", "2   Analysis", "3   Changes and conflicts") },
        @{ Path = "Tools\AboutPage.xaml"; Headings = @("FingVibe LAN Scanner", "Updates") }
    )) {
        $toolDocument = [System.Xml.XmlDocument]::new()
        $toolDocument.Load((Join-Path $appDirectory $toolPage.Path))
        $toolTitles = @()
        foreach ($band in @($toolDocument.SelectNodes("//*[local-name()='Border' and @Style='{StaticResource CardHeadingBandStyle}']"))) {
            $card = $band.ParentNode.ParentNode
            $first = $card.SelectSingleNode("./*/*[not(contains(local-name(), '.'))]")
            $icon = $band.SelectSingleNode(".//*[local-name()='FontIcon' and @Style='{StaticResource CardHeadingIconStyle}']")
            $title = $band.SelectSingleNode(".//*[local-name()='TextBlock' and @Style='{StaticResource CardHeadingTextStyle}']")
            if ($card.GetAttribute("Style") -cne "{StaticResource ScannerSummaryCardStyle}" -or $first -ne $band -or
                -not $icon -or -not $icon.GetAttribute("Glyph") -or -not $title -or $band.HasAttribute("Margin") -or
                $band.HasAttribute("Padding") -or $title.HasAttribute("FontSize") -or $title.HasAttribute("FontWeight") -or
                $title.HasAttribute("Foreground")) {
                throw "$($toolPage.Path) card headings must start their card with one shared band holding an icon and styled heading."
            }
            $toolTitles += $title.GetAttribute("Text")
        }
        $plainHeadings = @($toolDocument.SelectNodes("//*[local-name()='Border' and @Style='{StaticResource ScannerSummaryCardStyle}']//*[@Style='{ThemeResource SubtitleTextBlockStyle}' and @Text]") |
            Where-Object { $_.SelectSingleNode("ancestor::*[local-name()='Border' and @Style='{StaticResource ScannerSummaryCardStyle}'][1]").GetAttribute("Name", "http://schemas.microsoft.com/winfx/2006/xaml") -notin @($toolPage.Excluded) })
        if (($toolTitles -join "|") -cne ($toolPage.Headings -join "|") -or $plainHeadings.Count -ne 0) {
            throw "$($toolPage.Path) must use the shared card heading for exactly: $($toolPage.Headings -join ', '); found $($toolTitles -join ', ')."
        }
        if ($toolPage.Path -eq "Tools\NetworkHealthPage.xaml") {
            $setup = $toolDocument.SelectSingleNode("//*[@*[local-name()='Name']='ConnectionChecksCard']")
            if (-not $setup -or $setup.LocalName -cne "Expander" -or
                $setup.GetAttribute("Header") -cne "Diagnostic setup" -or
                $setup.GetAttribute("AutomationProperties.AutomationId") -cne "NetworkHealthConnectionChecks" -or
                $setup.GetAttribute("IsExpanded") -eq "True") {
                throw "Network health must preserve Diagnostic setup as an initially collapsed native expander with its existing automation ID."
            }
        }
    }
    $toolIcons = @(
        @{ Page = "SpeedTestPage"; Title = "Speed test"; Card = "SpeedTestCard"; Click = "SpeedTestCard_Click"; Icon = "speed-test" },
        @{ Page = "NetworkHealthPage"; Title = "Network health"; Card = "NetworkHealthCard"; Click = "NetworkHealthCard_Click"; Icon = "troubleshooting" },
        @{ Page = "AboutPage"; Title = "About FingVibe"; Card = "AboutCard"; Click = "AboutCard_Click"; Icon = "about" },
        @{ Page = "FingImportPage"; Title = "Import from Fing"; Card = "FingImportCard"; Click = "FingImportCard_Click"; Icon = "import" },
        @{ Page = "SqlEditorPage"; Title = "SQL editor"; Card = "SqlEditorCard"; Click = "SqlEditorCard_Click"; Icon = "sql-editor" },
        @{ Page = "DatabaseBackupsPage"; Title = "Database backups"; Card = "DatabaseBackupsCard"; Click = "DatabaseBackupsCard_Click"; Icon = "database-backups" },
        @{ Page = "RouteMapPage"; Title = "Route map"; Card = "RouteMapCard"; Click = "RouteMapCard_Click"; Icon = "route-map" }
    )
    $headerIcon = [System.Xml.XmlDocument]::new()
    $headerIcon.Load((Join-Path $appDirectory "PageHeaderIcon.xaml"))
    $headerIconRoot = $headerIcon.DocumentElement
    $colorIcon = $headerIconRoot.SelectSingleNode(".//*[local-name()='Image']")
    $monochromeIcon = $headerIconRoot.SelectSingleNode(".//*[local-name()='BitmapIcon']")
    if ($headerIconRoot.LocalName -cne "UserControl" -or $headerIconRoot.GetAttribute("Width") -cne "48" -or
        $headerIconRoot.GetAttribute("Height") -cne "48" -or $headerIconRoot.GetAttribute("IsHitTestVisible") -cne "False" -or
        $headerIconRoot.GetAttribute("IsTabStop") -cne "False" -or
        $headerIconRoot.GetAttribute("AutomationProperties.AccessibilityView") -cne "Raw" -or
        -not $colorIcon -or $colorIcon.GetAttribute("Stretch") -cne "Uniform" -or
        $colorIcon.GetAttribute("Style") -cne "{ThemeResource PageHeaderColorIconStyle}" -or
        $colorIcon.GetAttribute("AutomationProperties.AccessibilityView") -cne "Raw" -or
        -not $monochromeIcon -or $monochromeIcon.GetAttribute("ShowAsMonochrome") -cne "True" -or
        $monochromeIcon.GetAttribute("Foreground") -cne "{ThemeResource TextFillColorPrimaryBrush}" -or
        $monochromeIcon.GetAttribute("Style") -cne "{ThemeResource PageHeaderMonochromeIconStyle}" -or
        $monochromeIcon.GetAttribute("AutomationProperties.AccessibilityView") -cne "Raw") {
        throw "Page header icons must be decorative 48-DIP full-color art with a theme-colored single-color equivalent."
    }
    $appResources = [System.Xml.XmlDocument]::new()
    $appResources.Load((Join-Path $appDirectory "App.xaml"))
    foreach ($theme in @(
        @{ Key = "Light"; Color = "Visible"; Monochrome = "Collapsed" },
        @{ Key = "Dark"; Color = "Visible"; Monochrome = "Collapsed" },
        @{ Key = "HighContrast"; Color = "Collapsed"; Monochrome = "Visible" }
    )) {
        $dictionary = $appResources.SelectSingleNode("//*[local-name()='ResourceDictionary.ThemeDictionaries']/*[@*[local-name()='Key']='$($theme.Key)']")
        foreach ($style in @(
            @{ Key = "PageHeaderColorIconStyle"; Target = "Image"; Visibility = $theme.Color },
            @{ Key = "PageHeaderMonochromeIconStyle"; Target = "BitmapIcon"; Visibility = $theme.Monochrome }
        )) {
            $node = $dictionary.SelectSingleNode("./*[local-name()='Style' and @*[local-name()='Key']='$($style.Key)']")
            if (-not $node -or $node.GetAttribute("TargetType") -cne $style.Target -or
                $node.SelectSingleNode("./*[local-name()='Setter' and @Property='Visibility']").GetAttribute("Value") -cne $style.Visibility) {
                throw "$($theme.Key) page headers must show $($style.Target) as $($style.Visibility)."
            }
        }
    }
    foreach ($tool in $toolIcons) {
        $pageDocument = [System.Xml.XmlDocument]::new()
        $pageDocument.Load((Join-Path $appDirectory "Tools\$($tool.Page).xaml"))
        if ($tool.Page -eq "NetworkHealthPage") {
            $run = $pageDocument.SelectSingleNode("//*[@*[local-name()='Name']='RunButton']")
            if ($run.GetAttribute("Style") -cne "{ThemeResource AccentButtonStyle}") {
                throw "Run diagnostics must use the existing primary-action accent style."
            }
        }
        $card = $toolsDocument.SelectSingleNode("//*[@*[local-name()='Name']='$($tool.Card)']")
        if ($tool.Page -notin @("AboutPage", "NetworkHealthPage") -and ($card.LocalName -cne "Button" -or $card.GetAttribute("Click") -cne $tool.Click -or
            $card.GetAttribute("AutomationProperties.Name") -cne $tool.Title -or
            $card.SelectNodes(".//*[local-name()='Button' or local-name()='HyperlinkButton']").Count -ne 0)) {
            throw "$($tool.Title) must remain one landing button with its existing handler and accessible name."
        }
        $pageTitle = $pageDocument.SelectSingleNode("//*[local-name()='TextBlock' and @Text='$($tool.Title)' and @Style='{StaticResource PageHeaderTitleStyle}']")
        $titles = @($pageTitle)
        if ($tool.Page -notin @("AboutPage", "NetworkHealthPage")) {
            $titles += $card.SelectSingleNode(".//*[local-name()='TextBlock' and @Text='$($tool.Title)']")
        } elseif ($card) { throw "$($tool.Title) must not appear in Tools." }
        foreach ($title in $titles) {
            $isPageTitle = $title -eq $pageTitle
            $titleColumn = if ($isPageTitle) { "2" } else { "1" }
            # Page titles get wrapping and centering from the shared PageHeaderTitleStyle (#657).
            if (-not $title -or $title.GetAttribute("Grid.Column") -cne $titleColumn -or
                (-not $isPageTitle -and ($title.GetAttribute("TextWrapping") -cne "Wrap" -or
                    $title.GetAttribute("VerticalAlignment") -cne "Center"))) {
                throw "$($tool.Title) must wrap and center beside its icon."
            }
            $header = $title.ParentNode
            $columns = $header.SelectNodes("./*[local-name()='Grid.ColumnDefinitions']/*[local-name()='ColumnDefinition']")
            $expectedColumns = if ($isPageTitle) { 3 } else { 2 }
            $headerSpacing = if ($isPageTitle) { $header.GetAttribute("Style") -ceq "{StaticResource PageHeaderRowStyle}" }
                else { $header.GetAttribute("ColumnSpacing") -ceq "12" }
            if ($header.LocalName -cne "Grid" -or -not $headerSpacing -or
                $columns.Count -ne $expectedColumns -or $columns[0].GetAttribute("Width") -cne "Auto" -or
                $columns[$expectedColumns - 1].GetAttribute("Width") -cne "*") {
                throw "$($tool.Title) must reserve icon space and constrain the title for wrapping."
            }
            if ($isPageTitle) {
                $destination = if ($tool.Page -eq "AboutPage") { "Settings" }
                    elseif ($tool.Page -eq "NetworkHealthPage") { "Network" } else { "Tools" }
                $back = $header.SelectSingleNode("./*[local-name()='PageBackButton' and @Destination='$destination']")
                if (-not $back -or $columns[1].GetAttribute("Width") -cne "Auto" -or
                    $back.GetAttribute("Grid.Column") -notin @("", "0") -or
                    $header.SelectSingleNode("./*[local-name()='Button' or local-name()='PageBackButton' or local-name()='PageHeaderIcon' or local-name()='TextBlock']") -ne $back -or
                    $back.HasAttribute("Content") -or $back.HasChildNodes -or
                    $pageDocument.SelectNodes("//*[local-name()='PageBackButton']").Count -ne 1 -or
                    $back.HasAttribute("Style") -or
                    $back.HasAttribute("Width") -or $back.HasAttribute("Height")) {
                    throw "$($tool.Title) must have one content-safe shared Back control first in its title row."
                }
            }
            $icons = $header.SelectNodes("./*[local-name()='PageHeaderIcon']")
            if ($icons.Count -ne 1) { throw "$($tool.Title) must have exactly one decorative header icon." }
            $icon = $icons[0]
            if ($isPageTitle -and $icon.GetAttribute("Grid.Column") -cne "1") {
                throw "$($tool.Title) must keep its decorative icon with the heading after Back."
            }
            if ($icon.GetAttribute("Icon") -cne $tool.Icon -or $icon.HasAttribute("Width") -or $icon.HasAttribute("Height")) {
                throw "$($tool.Title) icon must use the shared 48-DIP '$($tool.Icon)' family icon on both surfaces."
            }
            foreach ($variant in @("color", "mono")) {
                if (-not (Test-Path -LiteralPath (Join-Path $appDirectory "Assets\PageIcons\$($tool.Icon)-$variant.png"))) {
                    throw "$($tool.Title) icon is missing its $variant family asset."
                }
            }
        }
        if ($tool.Page -eq "AboutPage" -and
            ($pageTitle.GetAttribute("Name", "http://schemas.microsoft.com/winfx/2006/xaml") -cne "PageHeading" -or
             $pageTitle.GetAttribute("IsTabStop") -cne "True")) {
            throw "About must preserve its named, keyboard-focusable heading."
        }
    }
    # #657: every main and tool page shares one compact fixed header: [Back, 16 DIP,] 48-DIP icon, 12 DIP, title.
    $headerStyles = @{}
    foreach ($key in @("PageHeaderRowStyle", "PageHeaderTitleStyle", "ScannerPageTitleStyle")) {
        $headerStyles[$key] = $appResources.SelectSingleNode("/*/*/*[local-name()='ResourceDictionary']/*[local-name()='Style' and @*[local-name()='Key']='$key']")
        if (-not $headerStyles[$key]) { throw "App resources must define $key." }
    }
    $headerSetters = {
        param($Style)
        $values = [ordered]@{}
        foreach ($setter in $Style.SelectNodes("./*[local-name()='Setter']")) { $values[$setter.GetAttribute("Property")] = $setter.GetAttribute("Value") }
        ($values.Keys | ForEach-Object { "$_=$($values[$_])" }) -join ";"
    }
    $styleOrder = @($appResources.SelectNodes("//*[local-name()='Style']/@*[local-name()='Key']") | ForEach-Object Value)
    if ($headerStyles.PageHeaderRowStyle.GetAttribute("TargetType") -cne "Grid" -or
        (& $headerSetters $headerStyles.PageHeaderRowStyle) -cne "ColumnSpacing=12;MinHeight={StaticResource PageHeaderControlHeight}" -or
        $headerStyles.PageHeaderTitleStyle.GetAttribute("TargetType") -cne "TextBlock" -or
        $headerStyles.PageHeaderTitleStyle.GetAttribute("BasedOn") -cne "{StaticResource ScannerPageTitleStyle}" -or
        (& $headerSetters $headerStyles.PageHeaderTitleStyle) -cne "Margin=0;VerticalAlignment=Center;TextWrapping=Wrap" -or
        $headerStyles.ScannerPageTitleStyle.GetAttribute("BasedOn") -cne "{StaticResource TitleTextBlockStyle}" -or
        $styleOrder.IndexOf("PageHeaderTitleStyle") -lt $styleOrder.IndexOf("ScannerPageTitleStyle")) {
        throw "The shared page header must be a background-free 12-DIP row of the shared 48-DIP header-control height with the 28-px semibold page title centered, wrapping and without its 8-DIP bottom margin."
    }
    $sharedHeaders = @(
        @{ Path = "Views\OverviewPageView.xaml"; Icon = "overview"; Title = "Overview" },
        @{ Path = "Views\NetworkPageView.xaml"; Icon = "network"; Title = "Network" },
        @{ Path = "Views\NetworkActivityPageView.xaml"; Icon = "network"; Title = "Activity"; Back = "Network"; Click = "BackButton_Click" },
        @{ Path = "Views\DevicesPageView.xaml"; Icon = "devices"; Title = "Devices"; TitleName = "DevicesHeading"; RowName = "DevicesHeaderRow"; Actions = "DevicesHeaderActions" },
        @{ Path = "Views\DeviceReviewPageView.xaml"; Icon = "devices"; Title = "Know your devices"; TitleName = "DeviceReviewHeading" },
        @{ Path = "Views\PeopleRoomsPageView.xaml"; Icon = "people-rooms"; Title = "People & rooms"; RowName = "PeopleRoomsHeadingRow"; Actions = "PeopleRoomsSearchBox" },
        @{ Path = "Views\SettingsPageView.xaml"; Icon = "tools"; Title = "Settings" },
        @{ Path = "Tools\ToolsPage.xaml"; Icon = "tools"; Title = "Tools"; TitleId = "ToolsPageTitle" },
        @{ Path = "Tools\SqlEditorPage.xaml"; Icon = "sql-editor"; Title = "SQL editor"; Back = "Tools"; Click = "Back_Click" },
        @{ Path = "Tools\FingImportPage.xaml"; Icon = "import"; Title = "Import from Fing"; Back = "Tools"; Click = "Back_Click" },
        @{ Path = "Tools\SpeedTestPage.xaml"; Icon = "speed-test"; Title = "Speed test"; Back = "Tools"; Click = "BackButton_Click" },
        @{ Path = "Tools\RouteMapPage.xaml"; Icon = "route-map"; Title = "Route map"; Back = "Tools"; Click = "BackButton_Click" },
        @{ Path = "Views\RoomMapPageView.xaml"; Icon = "rooms"; Title = "Room map"; Back = "Rooms"; Click = "BackToRoomsButton_Click"; RowName = "RoomMapHeadingRow"; BackName = "RoomMapBackButton"; Actions = "RoomMapActions" },
        @{ Path = "Tools\NetworkHealthPage.xaml"; Icon = "troubleshooting"; Title = "Network health"; Back = "Network"; Click = "BackButton_Click"; Actions = "MonitoringStatusChip" },
        @{ Path = "Tools\ServiceStatusPage.xaml"; Icon = "network"; Title = "Service status"; Back = "Network"; Click = "BackButton_Click"; Actions = "RefreshControls" },
        @{ Path = "Tools\DatabaseBackupsPage.xaml"; Icon = "database-backups"; Title = "Database backups"; Back = "Tools"; Click = "Back_Click"; BackName = "BackupsBackButton" },
        @{ Path = "Tools\AboutPage.xaml"; Icon = "about"; Title = "About FingVibe"; Back = "Settings"; Click = "Back_Click"; BackName = "BackToSettingsButton"; TitleName = "PageHeading" }
    )
    $xamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml"
    foreach ($entry in $sharedHeaders) {
        $document = [xml](Get-Content (Join-Path $appDirectory $entry.Path) -Raw)
        $rows = @($document.SelectNodes("//*[@Style='{StaticResource PageHeaderRowStyle}']"))
        $header = $rows[0]
        $headerHost = if ($header) { $header.ParentNode }
        $hostRows = if ($headerHost) { @($headerHost.SelectNodes("./*[local-name()='Grid.RowDefinitions']/*")) }
        $children = if ($header) { @($header.SelectNodes("./*[not(contains(local-name(), '.'))]")) }
        $columns = if ($header) { @($header.SelectNodes("./*[local-name()='Grid.ColumnDefinitions']/*")) }
        $hasBack = [bool]$entry.Back
        $expected = if ($hasBack) { @("PageBackButton", "PageHeaderIcon", "TextBlock") } else { @("PageHeaderIcon", "TextBlock") }
        # #755: a page may put its own summary, search or filters beside the title; the view wraps them into the
        # Auto row beneath the header when narrow, so the content then starts in row 2.
        $contentRow = if ($entry.Actions) { "2" } else { "1" }
        $headerAttributes = if ($entry.Actions) { @("Style", "Name", "VerticalAlignment") } else { @("Style", "Name") }
        if ($rows.Count -ne 1 -or $header.LocalName -cne "Grid" -or $headerHost.LocalName -cne "Grid" -or
            $header.GetAttribute("Grid.Row") -notin @("", "0") -or $hostRows.Count -lt [int]$contentRow + 1 -or
            @($hostRows | Select-Object -First $contentRow | Where-Object { $_.GetAttribute("Height") -cne "Auto" }).Count -ne 0 -or
            $header.SelectSingleNode("ancestor::*[local-name()='ScrollViewer']") -or
            -not $headerHost.SelectSingleNode("./*[@Grid.Row='$contentRow']") -or
            @($header.Attributes | Where-Object { $_.LocalName -notin $headerAttributes }).Count -ne 0 -or
            ($header.HasAttribute("VerticalAlignment") -and $header.GetAttribute("VerticalAlignment") -cne "Top") -or
            ($entry.RowName -and $header.GetAttribute("Name", $xamlNamespace) -cne $entry.RowName) -or
            (($children | ForEach-Object LocalName) -join ",") -cne ($expected -join ",") -or
            $columns.Count -ne $expected.Count -or
            (($columns | ForEach-Object { $_.GetAttribute("Width") }) -join ",") -cne ((@("Auto") * ($expected.Count - 1) + "*") -join ",")) {
            throw "$($entry.Path) must place exactly one shared page header (Back only on tool pages, then icon and title) in its own fixed Auto row above the content, with no local spacing, background or divider."
        }
        if ($entry.Actions) {
            $actions = $headerHost.SelectSingleNode("./*[@*[local-name()='Name']='$($entry.Actions)']")
            $hostColumns = @($headerHost.SelectNodes("./*[local-name()='Grid.ColumnDefinitions']/*") | ForEach-Object { $_.GetAttribute("Width") })
            if (-not $actions -or $actions.GetAttribute("Grid.Column") -cne "1" -or $actions.GetAttribute("Grid.Row") -notin @("", "0") -or
                ($hostColumns -join ",") -cne "Auto,*" -or $headerHost.HasAttribute("RowSpacing") -or
                -not $headerHost.GetAttribute("SizeChanged")) {
                throw "$($entry.Path) must place '$($entry.Actions)' beside the shared header in an Auto,* host whose size handler wraps it beneath the title."
            }
        }
        $icon = $children[$expected.Count - 2]
        $title = $children[$expected.Count - 1]
        $iconColumns = if ($hasBack) { @("1") } else { @("", "0") }
        $titleAttributes = @("Text", "Grid.Column", "Style", "Name", "IsTabStop")
        if ($entry.TitleId) { $titleAttributes += "AutomationProperties.AutomationId" }
        if ($icon.GetAttribute("Icon") -cne $entry.Icon -or $icon.GetAttribute("Grid.Column") -notin $iconColumns -or
            @($icon.Attributes | Where-Object { $_.LocalName -notin @("Icon", "Grid.Column") }).Count -ne 0 -or
            $title.GetAttribute("Text") -cne $entry.Title -or $title.GetAttribute("Grid.Column") -cne "$($expected.Count - 1)" -or
            $title.GetAttribute("Style") -cne "{StaticResource PageHeaderTitleStyle}" -or
            @($title.Attributes | Where-Object { $_.LocalName -notin $titleAttributes }).Count -ne 0 -or
            ($entry.TitleId -and $title.GetAttribute("AutomationProperties.AutomationId") -cne $entry.TitleId) -or
            ($entry.TitleName -and $title.GetAttribute("Name", $xamlNamespace) -cne $entry.TitleName)) {
            throw "$($entry.Path) must show the 48-DIP '$($entry.Icon)' icon then '$($entry.Title)' in the shared title style without local overrides."
        }
        if ($hasBack) {
            $back = $children[0]
            if ($back.GetAttribute("Destination") -cne $entry.Back -or $back.GetAttribute("BackRequested") -cne $entry.Click -or
                $back.HasAttribute("Style") -or $back.HasAttribute("Click") -or $back.HasAttribute("Content") -or
                $back.HasAttribute("AutomationProperties.Name") -or $back.HasChildNodes -or
                $back.GetAttribute("Grid.Column") -notin @("", "0") -or $back.HasAttribute("Margin") -or
                ($entry.BackName -and $back.GetAttribute("Name", $xamlNamespace) -cne $entry.BackName)) {
                throw "$($entry.Path) must keep its Back to $($entry.Back) action, handler and name first in the shared header."
            }
        }
        if (@($document.SelectNodes("//*[@Style='{StaticResource ScannerPageTitleStyle}']")).Count -ne 0) {
            throw "$($entry.Path) must use only the shared page-header title style."
        }
    }
    # #670: Device, Person and Room details use the identity variant of the shared header: Back, the entity's own
    # 48-DIP icon (short-name badge beneath it), 12 DIP, the name in the shared title style and only existing secondary text.
    $identityHeaders = @(
        @{ View = "DeviceDetailsPageView"; Row = "HeaderGrid"; Back = "DeviceBackButton"; Icon = "DeviceTypeIcon"; Title = "DeviceNameValue"
            TitleType = "DeviceDetailValue"; TitleStyle = "DeviceNameTitleStyle"; Secondary = "DeviceStatusText"; Columns = "Auto,Auto,*,Auto" },
        @{ View = "PersonDetailsPageView"; Row = "PersonDetailHeading"; Icon = "PersonDetailIcon"; IconType = "PersonIcon"; Title = "PersonDetailName"
            TitleType = "TextBlock"; Badge = "PersonDetailShortName"; Actions = "PersonDetailActions"; Columns = "Auto,48,*,Auto"
            Buttons = @("EditPersonDetailButton=EditPersonButton_Click", "DeletePersonDetailButton=DeletePersonButton_Click") },
        @{ View = "RoomDetailsPageView"; Row = "RoomDetailHeading"; Back = "RoomBackButton"; Icon = "RoomDetailIcon"; IconType = "RoomIcon"; Title = "RoomDetailName"
            TitleType = "TextBlock"; Badge = "RoomDetailShortName"; Actions = "RoomDetailActions"; Columns = "Auto,48,*,Auto"
            Buttons = @("EditRoomDetailButton=EditRoomButton_Click", "DeleteRoomDetailButton=DeleteRoomButton_Click") }
    )
    foreach ($entry in $identityHeaders) {
        $document = [xml](Get-Content (Join-Path $appDirectory "Views\$($entry.View).xaml") -Raw)
        $named = { param($Name) , @($document.SelectNodes("//*[@*[local-name()='Name']='$Name']")) }
        $rows = @($document.SelectNodes("//*[@Style='{StaticResource PageHeaderRowStyle}']"))
        $header = $rows[0]
        $pageGrid = $document.DocumentElement.SelectSingleNode("./*[local-name()='Grid']")
        $hostRows = @($pageGrid.SelectNodes("./*[local-name()='Grid.RowDefinitions']/*"))
        $scroll = $pageGrid.SelectSingleNode("./*[local-name()='ScrollViewer']")
        $children = if ($header) { @($header.SelectNodes("./*[not(contains(local-name(), '.'))]")) }
        $columns = if ($header) { @($header.SelectNodes("./*[local-name()='Grid.ColumnDefinitions']/*") | ForEach-Object { $_.GetAttribute("Width") }) }
        if ($rows.Count -ne 1 -or $header.LocalName -cne "Grid" -or $header.ParentNode -ne $pageGrid -or
            $header.GetAttribute("Name", $xamlNamespace) -cne $entry.Row -or $header.GetAttribute("Grid.Row") -notin @("", "0") -or
            $hostRows[0].GetAttribute("Height") -cne "Auto" -or -not $scroll -or [int]$scroll.GetAttribute("Grid.Row") -lt 1 -or
            $header.SelectSingleNode("ancestor::*[local-name()='ScrollViewer'] | .//*[local-name()='ScrollViewer']") -or
            @($header.Attributes | Where-Object { $_.LocalName -notin @("Style", "Name", "SizeChanged") }).Count -ne 0 -or
            ($columns -join ",") -cne $entry.Columns -or
            $header.SelectSingleNode(".//*[local-name()='PageHeaderIcon' or (local-name()='Border' and not(@*[local-name()='Name']='DetailsTabsHost')) or local-name()='Rectangle']")) {
            throw "$($entry.View) must place one identity header in its own fixed Auto row above the scrolling body, with no background, divider or family icon."
        }
        $back = $children[0]
        $icon = $children[1]
        $title = $children[2]
        $iconType = if ($entry.IconType) { $entry.IconType } else { "FontIcon" }
        if ($back.LocalName -cne "PageBackButton" -or $back.HasAttribute("Margin") -or $back.HasAttribute("Grid.Column") -or
            $back.HasAttribute("Grid.Row") -or $back.GetAttribute("Name", $xamlNamespace) -cne "$($entry.Back)" -or
            $icon.LocalName -cne $iconType -or $icon.GetAttribute("Name", $xamlNamespace) -cne $entry.Icon -or
            $icon.GetAttribute("Grid.Column") -cne "1" -or $icon.HasAttribute("Grid.Row") -or $icon.HasAttribute("Margin") -or
            $icon.GetAttribute("Width") -cne "48" -or $icon.GetAttribute("Height") -cne "48" -or $icon.GetAttribute("FontSize") -cne "48" -or
            $icon.GetAttribute("IsTextScaleFactorEnabled") -cne "False" -or
            $title.LocalName -cne $entry.TitleType -or $title.GetAttribute("Name", $xamlNamespace) -cne $entry.Title -or
            $title.GetAttribute("Grid.Column") -cne "2" -or $title.HasAttribute("Grid.Row") -or
            @($title.Attributes | Where-Object { $_.LocalName -in @("FontSize", "ValueFontSize", "FontWeight", "Margin", "TextTrimming") }).Count -ne 0 -or
            ($entry.TitleType -eq "TextBlock" -and $title.GetAttribute("Style") -cne "{StaticResource PageHeaderTitleStyle}") -or
            ($entry.TitleType -ne "TextBlock" -and ($title.GetAttribute("ValueStyle") -cne "{StaticResource $($entry.TitleStyle)}" -or
                $title.GetAttribute("RenameRequested") -cne "Rename_Click" -or $title.GetAttribute("VerticalAlignment") -cne "Center"))) {
            throw "$($entry.View) must order Back (shared 16-DIP gap), its own 48-DIP entity icon and the name in the shared title style without hand-set sizes."
        }
        foreach ($name in @($entry.Icon, $entry.Title, $entry.Badge, $entry.Secondary) | Where-Object { $_ }) {
            if ((& $named $name).Count -ne 1 -or -not $header.SelectSingleNode(".//*[@*[local-name()='Name']='$name']")) {
                throw "$($entry.View) must keep exactly one $name, inside its identity header."
            }
        }
        if ($entry.Secondary) {
            $secondary = (& $named $entry.Secondary)[0]
            if ($secondary.ParentNode -ne $header -or $secondary.GetAttribute("Grid.Row") -cne "1" -or
                $secondary.GetAttribute("Grid.Column") -cne "2" -or $secondary.GetAttribute("TextWrapping") -cne "Wrap" -or
                $secondary.GetAttribute("Foreground") -cne "{ThemeResource TextFillColorSecondaryBrush}") {
                throw "$($entry.View) must show its existing $($entry.Secondary) as a wrapping secondary line under the title."
            }
        }
        if ($entry.Badge) {
            $badge = (& $named $entry.Badge)[0]
            if ($badge.ParentNode -ne $header -or $badge.LocalName -cne "TextBlock" -or $badge.GetAttribute("Grid.Row") -cne "1" -or
                $badge.GetAttribute("Grid.Column") -cne "1" -or $badge.GetAttribute("FontSize") -cne "18" -or
                $badge.GetAttribute("FontWeight") -cne "SemiBold" -or $badge.GetAttribute("MinWidth") -cne "48" -or
                $badge.GetAttribute("TextAlignment") -cne "Center" -or $badge.GetAttribute("HorizontalAlignment") -cne "Left") {
                throw "$($entry.View) must keep its short-name badge centered beneath the 48-DIP icon without widening the icon slot."
            }
        }
        if ($entry.Actions) {
            $actions = (& $named $entry.Actions)[0]
            $buttons = @($actions.SelectNodes("./*[local-name()='Button']") | ForEach-Object {
                "$($_.GetAttribute('Name', $xamlNamespace))=$($_.GetAttribute('Click'))" })
            $viewCode = Get-Content (Join-Path $appDirectory "Views\$($entry.View).xaml.cs") -Raw
            if ($actions.ParentNode -ne $header -or $actions.GetAttribute("Grid.Column") -cne "3" -or
                ($buttons -join "|") -cne ($entry.Buttons -join "|") -or
                $viewCode -notmatch "Grid\.SetRow\($($entry.Actions), inline \? 0 : 2\)" -or
                $viewCode -notmatch "Grid\.SetColumn\($($entry.Actions), inline \? 3 : 2\)") {
                throw "$($entry.View) must keep Edit and Delete after the title, wrapping them beneath it only when the title would be squeezed."
            }
        }
    }
    # #659: the shared D3 quiet segmented tabs end the Device Details header row (wrapping beneath it only when the
    # single-line name would be squeezed), with one App-level look and no local SelectorBarItem overrides.
    $deviceXaml = Get-Content (Join-Path $appDirectory "Views\DeviceDetailsPageView.xaml") -Raw
    $deviceDocument = [xml]$deviceXaml
    $deviceCode = Get-Content (Join-Path $appDirectory "Views\DeviceDetailsPageView.xaml.cs") -Raw
    $tabsHost = $deviceDocument.SelectSingleNode("//*[@*[local-name()='Name']='DetailsTabsHost']")
    $deviceHeader = $deviceDocument.SelectSingleNode("//*[@*[local-name()='Name']='HeaderGrid']")
    $tabItems = @($tabsHost.SelectNodes("./*[local-name()='SelectorBar']/*[local-name()='SelectorBarItem']"))
    if ($tabsHost.ParentNode -ne $deviceHeader -or $tabsHost.GetAttribute("Grid.Column") -cne "3" -or
        $tabsHost.HasAttribute("Grid.Row") -or $tabsHost.HasAttribute("Margin") -or
        $tabsHost.GetAttribute("Style") -cne "{StaticResource PageHeaderTabTrackStyle}" -or
        @($tabsHost.Attributes | Where-Object { $_.LocalName -notin @("Name", "Grid.Column", "Style") }).Count -ne 0 -or
        $tabsHost.SelectSingleNode("following-sibling::*") -or
        $deviceHeader.GetAttribute("SizeChanged") -cne "HeaderGrid_SizeChanged" -or
        (@($deviceHeader.SelectNodes("./*[local-name()='Grid.RowDefinitions']/*")).Count) -ne 3 -or
        (@($deviceHeader.ParentNode.SelectNodes("./*[local-name()='Grid.RowDefinitions']/*") | ForEach-Object { $_.GetAttribute("Height") }) -join ",") -cne "Auto,*" -or
        $deviceHeader.ParentNode.GetAttribute("RowSpacing") -cne "16" -or
        $deviceHeader.SelectSingleNode("following-sibling::*[1]").LocalName -cne "ScrollViewer" -or
        $deviceHeader.SelectSingleNode("following-sibling::*[1]").GetAttribute("Grid.Row") -cne "1" -or
        -not $tabsHost.SelectSingleNode("./*[local-name()='SelectorBar' and @*[local-name()='Name']='DetailsTabs' and @Style='{StaticResource PageHeaderTabsStyle}']") -or
        $tabItems.Count -ne 2 -or @($tabItems | Where-Object {
            $_.GetAttribute("Style") -cne "{StaticResource PageHeaderTabItemStyle}" -or $_.HasAttribute("Padding") -or
            $_.HasAttribute("CornerRadius") -or $_.HasAttribute("Background") }).Count -ne 0 -or
        $deviceXaml -match 'SelectorBarItem(Background|Foreground)|DetailsSectionSelection' -or
        $deviceDocument.SelectSingleNode("//*[local-name()='UserControl.Resources']//*[local-name()='Style' and (@TargetType='SelectorBar' or @TargetType='SelectorBarItem')]") -or
        $deviceCode -match 'OverviewSelected|HistorySelected' -or
        $deviceCode -notmatch 'Grid\.SetRow\(DetailsTabsHost, inline \? 0 : 2\)' -or
        $deviceCode -notmatch 'Grid\.SetColumn\(DetailsTabsHost, inline \? 3 : 0\)' -or
        $deviceCode -notmatch 'Grid\.SetColumnSpan\(DetailsTabsHost, inline \? 1 : 4\)' -or
        $deviceCode -notmatch 'title >= 160 \* new Windows\.UI\.ViewManagement\.UISettings\(\)\.TextScaleFactor') {
        throw "Device Details tabs must use the shared quiet page-tab style at the right end of the identity header, wrapping left-aligned beneath it only when the name would keep less than 160 DIP, with the body 16 DIP below."
    }
    $tabStyles = @{}
    foreach ($key in @("PageHeaderSingleLineTitleStyle", "PageHeaderTabTrackStyle", "PageHeaderTabsStyle", "PageHeaderTabItemStyle")) {
        $tabStyles[$key] = $appResources.SelectSingleNode("/*/*/*[local-name()='ResourceDictionary']/*[local-name()='Style' and @*[local-name()='Key']='$key']")
        if (-not $tabStyles[$key]) { throw "App resources must define $key." }
    }
    $itemTemplate = $tabStyles.PageHeaderTabItemStyle.SelectSingleNode(".//*[local-name()='ControlTemplate']")
    $itemStates = @($itemTemplate.SelectNodes(".//*[local-name()='VisualStateGroup' and @*[local-name()='Name']='CombinedStates']/*[local-name()='VisualState']") |
        ForEach-Object { $_.GetAttribute("Name", $xamlNamespace) })
    $selectedSetters = { param($State)
        @($itemTemplate.SelectNodes(".//*[local-name()='VisualState' and @*[local-name()='Name']='$State']//*[local-name()='Setter']") |
            ForEach-Object { "$($_.GetAttribute('Target'))=$($_.GetAttribute('Value'))" }) }
    $pill = $itemTemplate.SelectSingleNode(".//*[local-name()='Rectangle' and @*[local-name()='Name']='PART_SelectionVisual']")
    if ((& $headerSetters $tabStyles.PageHeaderSingleLineTitleStyle) -cne "TextWrapping=NoWrap;TextTrimming=CharacterEllipsis" -or
        $tabStyles.PageHeaderSingleLineTitleStyle.GetAttribute("BasedOn") -cne "{StaticResource PageHeaderTitleStyle}" -or
        (& $headerSetters $tabStyles.PageHeaderTabTrackStyle) -cne "MinHeight={StaticResource PageHeaderControlHeight};Padding=4;CornerRadius=8;BorderThickness=1;Background={ThemeResource PageHeaderTabTrackBackgroundBrush};BorderBrush={ThemeResource PageHeaderTabTrackBorderBrush};HorizontalAlignment=Left;VerticalAlignment=Center" -or
        (& $headerSetters $tabStyles.PageHeaderTabsStyle) -cne "Padding=0;VerticalAlignment=Stretch" -or
        (& $headerSetters $tabStyles.PageHeaderTabItemStyle) -notmatch '(^|;)MinHeight=38;CornerRadius=6;' -or
        ($itemStates -join ",") -cne "UnselectedNormal,UnselectedPointerOver,UnselectedPressed,SelectedNormal,SelectedPointerOver,SelectedPressed" -or
        @("SelectedNormal", "SelectedPointerOver", "SelectedPressed" | Where-Object {
            $setters = & $selectedSetters $_
            $setters -notcontains "PART_TextVisual.FontWeight=SemiBold" -or $setters -notcontains "PART_SelectionVisual.Opacity=1" -or
            $setters -notcontains "Surface.BorderBrush={ThemeResource PageHeaderTabSelectedBorderBrush}" }).Count -ne 0 -or
        -not $pill -or $pill.GetAttribute("Width") -cne "16" -or $pill.GetAttribute("Height") -cne "3" -or
        -not $itemTemplate.SelectSingleNode(".//*[local-name()='TextBlock' and @FontWeight='SemiBold' and @Opacity='0']") -or
        -not $itemTemplate.SelectSingleNode(".//*[local-name()='TextBlock' and @*[local-name()='Name']='PART_TextVisual']") -or
        -not $itemTemplate.SelectSingleNode("./*[local-name()='Grid' and @*[local-name()='Name']='PART_ContainerRoot']")) {
        throw "The shared page tabs must be a 48-DIP neutral track of 38-DIP items whose selected state is a raised surface, semibold text and a 16x3 pill (never colour alone) at a fixed width."
    }
    $tabBrushes = @("PageHeaderTabTrackBackgroundBrush", "PageHeaderTabTrackBorderBrush", "PageHeaderTabForegroundBrush",
        "PageHeaderTabForegroundPointerOverBrush", "PageHeaderTabForegroundPressedBrush", "PageHeaderTabBackgroundPointerOverBrush",
        "PageHeaderTabBackgroundPressedBrush", "PageHeaderTabBorderPointerOverBrush", "PageHeaderTabSelectedBackgroundBrush",
        "PageHeaderTabSelectedBackgroundPointerOverBrush", "PageHeaderTabSelectedBackgroundPressedBrush",
        "PageHeaderTabSelectedForegroundBrush", "PageHeaderTabPillBrush", "PageHeaderTabSelectedBorderBrush")
    foreach ($theme in @("Light", "Dark", "HighContrast")) {
        $dictionary = $appResources.SelectSingleNode("//*[local-name()='ResourceDictionary.ThemeDictionaries']/*[@*[local-name()='Key']='$theme']")
        foreach ($brush in $tabBrushes) {
            $node = $dictionary.SelectSingleNode("./*[@*[local-name()='Key']='$brush']")
            if (-not $node -or ($theme -eq "HighContrast" -and $node.GetAttribute("Color") -notmatch '^\{ThemeResource SystemColor\w+Color\}$')) {
                throw "The $theme theme must define $brush$(if ($theme -eq 'HighContrast') { ' from system colours' })."
            }
        }
    }
    $deviceDetails = [xml](Get-Content (Join-Path $appDirectory "Views\DeviceDetailsPageView.xaml") -Raw)
    $deviceNameStyle = $deviceDetails.SelectSingleNode("//*[local-name()='Style' and @*[local-name()='Key']='DeviceNameTitleStyle']")
    $deviceNameFont = $deviceNameStyle.SelectSingleNode("./*[local-name()='Setter' and @Property='FontFamily']")
    if ($deviceNameStyle.GetAttribute("TargetType") -cne "TextBlock" -or
        $deviceNameStyle.GetAttribute("BasedOn") -cne "{StaticResource PageHeaderSingleLineTitleStyle}" -or
        $deviceNameStyle.ChildNodes.Count -ne 1 -or $deviceNameFont.GetAttribute("Value") -cne "Segoe UI Emoji") {
        throw "The Device Details name must use the Devices list emoji-capable font while inheriting all shared single-line title behavior."
    }
    $valueCode = Get-Content (Join-Path $appDirectory "Views\DeviceDetailValue.cs") -Raw
    if ($valueCode -notmatch 'DependencyProperty ValueStyleProperty' -or
        $valueCode -notmatch '(?s)ValueStyleChanged.*?_value\.ClearValue\(TextBlock\.TextWrappingProperty\);\s*detail\._value\.ClearValue\(TextBlock\.FontSizeProperty\);\s*detail\._value\.Style =' -or
        $valueCode -match 'ValueFontSize') {
        throw "The Device Details name must take the shared page-title style, including its wrapping, rather than a hand-set font size or wrap."
    }
    # #658: one quiet reusable Back control on every tool and detail page; pages own navigation, guards and cleanup.
    $backControlStyle = @($appResources.SelectNodes("/*/*/*[local-name()='ResourceDictionary']/*[local-name()='Style' and @TargetType='local:PageBackButton']"))
    $controlHeight = @($appResources.SelectNodes("/*/*/*[local-name()='ResourceDictionary']/*[@*[local-name()='Key']='PageHeaderControlHeight']"))
    $appResourceKeys = @($appResources.SelectNodes("/*/*/*[local-name()='ResourceDictionary']/*/@*[local-name()='Key' or local-name()='TargetType']") | ForEach-Object Value)
    if ($controlHeight.Count -ne 1 -or $controlHeight[0].LocalName -cne "Double" -or $controlHeight[0].InnerText -cne "48" -or
        $appResourceKeys.IndexOf("PageHeaderControlHeight") -gt $appResourceKeys.IndexOf("PageHeaderRowStyle") -or
        $backControlStyle.Count -ne 1 -or $backControlStyle[0].HasAttribute("x:Key") -or
        $backControlStyle[0].GetAttribute("BasedOn") -cne "{StaticResource SubtleButtonStyle}" -or
        (& $headerSetters $backControlStyle[0]) -cne "MinHeight={StaticResource PageHeaderControlHeight};Padding=12,8;Margin=0,0,4,0;VerticalContentAlignment=Center" -or
        $appResourceKeys.IndexOf("PageHeaderControlHeight") -gt $appResourceKeys.IndexOf("local:PageBackButton")) {
        throw "The shared Back must be one implicit SubtleButtonStyle-based style (transparent and borderless at rest, subtle hover/pressed fill, system colours in high contrast) with the shared 48-DIP PageHeaderControlHeight minimum and the 4-DIP header gap margin, without a local look."
    }
    $backControlCode = Get-Content (Join-Path $appDirectory "PageBackButton.cs") -Raw
    foreach ($pattern in @('class PageBackButton : Button\b', 'DependencyProperty DestinationProperty', 'DependencyProperty AccessibleDestinationProperty',
        'event RoutedEventHandler\? BackRequested', 'Click \+= \(_, args\) => BackRequested\?\.Invoke\(this, args\)', 'Glyph = "\\uE72B"',
        '\$"Back to \{', 'AutomationProperties\.SetName\(this, name\)', '_toolTip\.Content = name', 'ToolTipService\.SetToolTip\(this, _toolTip\)',
        'SetAccessibilityView\(_toolTip, AccessibilityView\.Raw\)', 'SetAccessibilityView\(_destinationText, AccessibilityView\.Raw\)')) {
        if ($backControlCode -notmatch $pattern) {
            throw "PageBackButton must stay a native Button that shows its destination and derives its name and tooltip 'Back to {destination}' ($pattern)."
        }
    }
    $backPages = @(
        @{ Path = "Tools\AboutPage.xaml"; Destination = "Settings"; Handler = "Back_Click"; Name = "BackToSettingsButton" },
        @{ Path = "Tools\DatabaseBackupsPage.xaml"; Destination = "Tools"; Handler = "Back_Click"; Name = "BackupsBackButton" },
        @{ Path = "Tools\FingImportPage.xaml"; Destination = "Tools"; Handler = "Back_Click" },
        @{ Path = "Tools\NetworkHealthPage.xaml"; Destination = "Network"; Handler = "BackButton_Click" },
        @{ Path = "Views\NetworkActivityPageView.xaml"; Destination = "Network"; Handler = "BackButton_Click" },
        @{ Path = "Tools\ServiceStatusPage.xaml"; Destination = "Network"; Handler = "BackButton_Click" },
        @{ Path = "Tools\SpeedTestPage.xaml"; Destination = "Tools"; Handler = "BackButton_Click" },
        @{ Path = "Tools\RouteMapPage.xaml"; Destination = "Tools"; Handler = "BackButton_Click" },
        @{ Path = "Tools\SqlEditorPage.xaml"; Destination = "Tools"; Handler = "Back_Click" },
        @{ Path = "Views\RoomMapPageView.xaml"; Destination = "Rooms"; Handler = "BackToRoomsButton_Click"; Name = "RoomMapBackButton"; AutomationId = "RoomMapBackButton" },
        @{ Path = "Views\DeviceDetailsPageView.xaml"; Destination = "Devices"; Spoken = "devices"; Handler = "BackToDevicesButton_Click"; Name = "DeviceBackButton"; AutomationId = "DeviceBackButton" },
        @{ Path = "Views\PersonDetailsPageView.xaml"; Destination = "People & rooms"; Spoken = "people and rooms"; Handler = "BackToPeopleButton_Click" },
        @{ Path = "Views\RoomDetailsPageView.xaml"; Destination = "People & rooms"; Spoken = "people and rooms"; Handler = "BackToRoomsButton_Click"; Name = "RoomBackButton"; AutomationId = "RoomBackButton" }
    )
    foreach ($entry in $backPages) {
        $pageXaml = Get-Content (Join-Path $appDirectory $entry.Path) -Raw
        $document = [xml]$pageXaml
        $backs = @($document.SelectNodes("//*[local-name()='PageBackButton']"))
        $back = $backs[0]
        $allowed = @("Destination", "AccessibleDestination", "BackRequested", "Name", "AutomationProperties.AutomationId", "Margin", "Grid.Column")
        if ($backs.Count -ne 1 -or $back.NamespaceURI -notin @("using:FingVibe.App") -or
            $back.GetAttribute("Destination") -cne $entry.Destination -or
            $back.GetAttribute("AccessibleDestination") -cne "$($entry.Spoken)" -or
            $back.GetAttribute("BackRequested") -cne $entry.Handler -or
            $back.GetAttribute("Name", $xamlNamespace) -cne "$($entry.Name)" -or
            $back.GetAttribute("AutomationProperties.AutomationId") -cne "$($entry.AutomationId)" -or
            $back.GetAttribute("Margin") -cne "$($entry.Margin)" -or $back.HasChildNodes -or
            @($back.Attributes | Where-Object { $_.LocalName -notin $allowed -and $_.Name -notlike "xmlns*" }).Count -ne 0 -or
            @($document.SelectNodes("//*[local-name()='Button' and starts-with(@AutomationProperties.Name, 'Back to ')]")).Count -ne 0 -or
            $pageXaml -match '&#x2190;|\u2190|&#xE72B;|PageBackButtonStyle|PageHeaderBackButtonStyle|PageHeaderSizing') {
            throw "$($entry.Path) must use exactly one shared Back control to '$($entry.Destination)' with its existing handler, name and automation ID, and no hand-built arrow, style or sizing."
        }
    }
    $backUses = @(Get-ChildItem $appDirectory -Recurse -Include *.xaml, *.cs | Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' } |
        Select-String -Pattern '<(local|app):PageBackButton\b' -AllMatches | ForEach-Object { $_.Matches })
    $retiredBack = @(Get-ChildItem $appDirectory -Recurse -Include *.xaml, *.cs | Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' } |
        Select-String -Pattern 'PageBackButtonStyle|PageHeaderBackButtonStyle|PageHeaderSizing|ReferenceHeight')
    if ($backUses.Count -ne $backPages.Count -or $retiredBack.Count -ne 0 -or
        (Test-Path -LiteralPath (Join-Path $appDirectory "PageHeaderSizing.cs"))) {
        throw "Only the $($backPages.Count) tool and detail pages may use the shared Back control (found $($backUses.Count)), and the retired Back styles and reference sizing must stay removed."
    }
    foreach ($runtime in @(
        @{ Path = "Views\DeviceDetailsPageView.xaml.cs"; Button = "DeviceBackButton"; Pattern = 'DeviceBackButton\.Destination = review \? "Know your devices" : roomMap \? "Room map" : "Devices"' },
        @{ Path = "Views\RoomDetailsPageView.xaml.cs"; Button = "RoomBackButton"; Pattern = 'RoomBackButton\.Destination = roomMap \? "Room map" : "People & rooms"' },
        @{ Path = "Views\RoomMapPageView.xaml.cs"; Button = "RoomMapBackButton"; Pattern = '(?s)RoomMapBackButton\.Destination = origin switch.*RoomMapOrigin\.Tools => "Tools".*_ => "Rooms"' }
    )) {
        $runtimeCode = Get-Content (Join-Path $appDirectory $runtime.Path) -Raw
        if ($runtimeCode -notmatch $runtime.Pattern -or
            $runtimeCode -match "(SetName|SetToolTip)\(\s*$($runtime.Button)\b|$($runtime.Button)\.Content\s*=") {
            throw "$($runtime.Path) must route its runtime Back destination through the shared control so text, name and tooltip change together."
        }
    }
    $sqlCode = Get-Content (Join-Path $appDirectory "Tools\SqlEditorPage.xaml.cs") -Raw
    $importCode = Get-Content (Join-Path $appDirectory "Tools\FingImportPage.xaml.cs") -Raw
    if ($sqlCode -notmatch '(?s)async void Back_Click\(object sender, RoutedEventArgs e\)\s*\{\s*await StopAsync\(\);\s*BackRequested\?\.Invoke' -or
        $importCode -notmatch '(?s)void Back_Click\(object sender, RoutedEventArgs e\)\s*\{\s*if \(!_busy\) BackRequested\?\.Invoke') {
        throw "Pages must keep their own leave guards and tool cleanup in their Back handlers."
    }
    $headerUses = @(Get-ChildItem $appDirectory -Recurse -Filter *.xaml | Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' } |
        Select-String -Pattern 'PageHeaderRowStyle\}' -AllMatches | ForEach-Object { $_.Matches })
    if ($headerUses.Count -ne $sharedHeaders.Count + $identityHeaders.Count) {
        throw "Only the $($sharedHeaders.Count) covered main and tool pages and the $($identityHeaders.Count) identity detail headers may use the shared page header; found $($headerUses.Count)."
    }
    $shellCode = (Get-ChildItem (Join-Path $appDirectory "MainWindow*.cs") |
        ForEach-Object { Get-Content $_.FullName -Raw }) -join "`n"
    foreach ($page in $pageViews.Keys) {
        $view = $pageViews[$page]
        $node = $applicationDocument.SelectSingleNode("//*[@*[local-name()='Name']='$page']")
        if ($node.LocalName -cne $view -or $node.ChildNodes.Count -ne 0) {
            throw "$page must be composed as $view without inline page content."
        }
        $viewDocument = [System.Xml.XmlDocument]::new()
        $viewDocument.Load((Join-Path $appDirectory "Views\$view.xaml"))
        if ($viewDocument.DocumentElement.LocalName -cne "UserControl" -or
            $viewDocument.DocumentElement.GetAttribute("Class", "http://schemas.microsoft.com/winfx/2006/xaml") -cne "FingVibe.App.Views.$view") {
            throw "$view must have its own UserControl namescope and class."
        }
        $viewCode = (Get-ChildItem (Join-Path $appDirectory "Views\$view.*.cs") |
            ForEach-Object { Get-Content $_.FullName -Raw }) -join "`n"
        if ($viewCode -match '(?m)^\s*(public|internal)\s+(TextBlock|TextBox|ComboBox|Button|ListView|ScrollViewer|Grid|Image|FontIcon|Expander)\??\s+\w+\s*(\{|=>)') {
            throw "$view must not expose its child controls."
        }
        foreach ($child in $viewDocument.SelectNodes("//*[@*[local-name()='Name']]")) {
            if ($child.LocalName -in @("VisualState", "VisualStateGroup")) { continue }
            $childName = $child.GetAttribute("Name", "http://schemas.microsoft.com/winfx/2006/xaml")
            # Native AppWindow properties are not references to page child controls.
            $childReferencePattern = "(?<!\bAppWindow\.)\b$([regex]::Escape($childName))\b"
            if ($childName -ne $page -and $shellCode -cmatch $childReferencePattern) {
                throw "Shell code must use $view APIs, not the child control $childName."
            }
        }
        foreach ($attribute in $viewDocument.SelectNodes("//@*")) {
            if ($attribute.Value.StartsWith("{ThemeResource ") -and -not $attribute.Value.EndsWith("}")) {
                throw "Unclosed ThemeResource in $view."
            }
            if ($attribute.LocalName -in @("Click", "ItemClick", "TextChanged", "SelectionChanged", "SizeChanged") -and
                $viewCode -notmatch "\b$([regex]::Escape($attribute.Value))\s*\(") {
                throw "$view must own handler $($attribute.Value)."
            }
        }
    }
    foreach ($view in @("DevicesPageView", "SettingsPageView")) {
        $viewCode = Get-Content (Join-Path $appDirectory "Views\$view.xaml.cs") -Raw
        if ($viewCode -notmatch 'DeviceColumnLayout Columns => DeviceColumnLayout.Current') {
            throw "$view must bind the shared table column layout."
        }
        $details = [xml](Get-Content (Join-Path $appDirectory "Views\DeviceDetailsPageView.xaml") -Raw)
        $overview = $details.SelectSingleNode("//*[@*[local-name()='Name']='NetworkOverviewCard']")
        $assignments = $details.SelectSingleNode("//*[@*[local-name()='Name']='AssignmentsCard']")
        $identification = $details.SelectSingleNode("//*[@*[local-name()='Name']='IdentificationCard']")
        $ports = $details.SelectSingleNode("//*[@*[local-name()='Name']='PortsServicesCard']")
        $serviceDiscovery = $details.SelectSingleNode("//*[@*[local-name()='Name']='ServiceDiscoveryCard']")
        if ($overview.ParentNode -ne $assignments.ParentNode -or
            $assignments.GetAttribute("Grid.Column") -ne "1" -or
            $identification.ParentNode -ne $overview.ParentNode.ParentNode -or
            $identification.NextSibling -ne $serviceDiscovery -or $serviceDiscovery.NextSibling -ne $ports) {
            throw "Details must put network/assignments in the top row, then full-width identification, service discovery and ports."
        }
        $assignmentLayout = $assignments.FirstChild
        $assignmentNote = $details.SelectSingleNode("//*[@*[local-name()='Name']='DeviceAssignmentStatusText']")
        if ($overview.GetAttribute("VerticalAlignment") -ne "Stretch" -or
            $assignments.GetAttribute("VerticalAlignment") -ne "Stretch" -or
            $assignmentLayout.LocalName -ne "Grid" -or
            $assignmentLayout.FirstChild.LastChild.GetAttribute("Height") -ne "*" -or
            [int]$assignmentNote.GetAttribute("Grid.Row") -ne $assignmentLayout.FirstChild.ChildNodes.Count - 1 -or
            $assignmentNote.GetAttribute("VerticalAlignment") -ne "Bottom") {
            throw "Top-row cards must share their height, with the assignments note anchored at the bottom."
        }
        $networkNote = $details.SelectSingleNode("//*[@*[local-name()='Name']='DeviceAddressSourceText']")
        if ($networkNote.ParentNode.GetAttribute("VerticalAlignment") -ne "Bottom" -or
            $networkNote.ParentNode.GetAttribute("Grid.Row") -ne "2" -or
            $overview.FirstChild.FirstChild.LastChild.GetAttribute("Height") -ne "*") {
            throw "The network footnote must stay aligned with the Assignments footer when usage evidence grows."
        }
        $valueCode = Get-Content (Join-Path $appDirectory "Views\DeviceDetailValue.cs") -Raw
        if ($valueCode -notmatch 'HyperlinkButton _browser' -or
            $valueCode -notmatch '_valueRow.Children.Add\(_copy\)' -or
            $valueCode -notmatch '_copy.Opacity = _rename.Opacity = visible' -or
            $valueCode -notmatch '_rename.FocusState != FocusState.Unfocused') {
            throw "Details must keep native browser links and reserved hover/focus copy actions beside values."
        }
    }
