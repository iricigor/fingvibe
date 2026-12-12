function Wait-DeviceScan {
    $null = Wait-UiRegressionState -TimeoutMilliseconds 30000 -PollMilliseconds 50 -Description 'device scan completion' -Condition {
        $button = Find-SidebarElement AutomationId ScanButton -Optional
        $button -and $button.Current.IsEnabled
    }
}

function Test-SharedScanContext([string] $Sentinel, [switch] $Cancel,
    [ValidateSet('Name', 'AutomationId')][string] $SentinelProperty = 'Name') {
    $null = Find-SidebarElement $SentinelProperty $Sentinel
    $network = (Get-SidebarScanNetwork).Network
    if (Test-Path -LiteralPath $scanHoldPath) { throw 'A prior scan hold was not released.' }
    [IO.File]::WriteAllText($scanHoldPath, 'Observe the current page before completing the shared scan.')
    try {
        Focus-SidebarWindow
        (Find-SidebarElement AutomationId ScanButton).SetFocus()
        [SidebarReviewKeyboard]::Tap(0x20)
        $cancelButton = Wait-UiRegressionState -Description 'keyboard scan cancellation action' -Condition {
            $button = Find-SidebarElement AutomationId CancelButton -Optional
            if ($button -and $button.Current.IsEnabled -and $button.Current.HasKeyboardFocus) { return $button }
        }
        $null = Find-SidebarElement $SentinelProperty $Sentinel
        if (-not $cancelButton.Current.IsEnabled -or -not $cancelButton.Current.HasKeyboardFocus -or
            (Find-SidebarElement AutomationId ScanNetworkMenuButton).Current.IsEnabled -or
            (Find-SidebarElement AutomationId ScanButton -Optional)) {
            throw 'A shared scan must preserve its page, lock its LAN and transfer keyboard focus to Cancel scan.'
        }
        $null = Find-SidebarElement AutomationId ScanProgressBar
        if ($Cancel) {
            [SidebarReviewKeyboard]::Tap(0x20)
        }
        else {
            Remove-Item -LiteralPath $scanHoldPath
        }
        Wait-DeviceScan
        $null = Find-SidebarElement $SentinelProperty $Sentinel
        if (-not (Find-SidebarElement AutomationId ScanButton).Current.HasKeyboardFocus -or
            (Find-SidebarElement AutomationId CancelButton -Optional)) {
            throw 'Ending a shared scan must retain the selected LAN and page and restore Scan LAN focus.'
        }
        if ((Get-SidebarScanNetwork).Network -ne $network) { throw 'Ending a scan must retain the selected LAN.' }
    }
    finally {
        if (Test-Path -LiteralPath $scanHoldPath) { Remove-Item -LiteralPath $scanHoldPath }
    }
}

function Test-DeviceRefresh {
    $snapshotPath = $env:FINGVIBE_UI_REVIEW_SNAPSHOT
    if (-not $snapshotPath) { throw 'Device refresh checks require an isolated review snapshot.' }
    $snapshot = if (Test-Path -LiteralPath $snapshotPath) { [IO.File]::ReadAllBytes($snapshotPath) } else { $null }
    try {
        Set-SidebarWindowWidth $expandedWidth
        Select-SidebarPage Overview "Public IP"
        $scan = Find-SidebarElement AutomationId ScanButton
        $scan.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        Wait-DeviceScan
        $null = Find-SidebarElement Name "Public IP"
        Select-SidebarPage Devices "Search devices"
        if ((Find-SidebarElement AutomationId ResultCountText).Current.Name -ne "Showing 1 device") {
            throw "The loopback scan must display exactly one device."
        }
        foreach ($page in @(
            @("Devices", "Search devices"),
            @("Overview", "Public IP"),
            @("Network", "Public IP address"),
            @("People & rooms", "Search people and rooms"),
            @("Tools", "Speed test"),
            @("Settings", "Window backdrop")
        )) {
            Select-SidebarPage $page[0] $page[1]
            Assert-SharedNetworkHeader
            if ($page[0] -eq 'Network') {
                # The heading can scroll offscreen without leaving the Network page.
                Test-SharedScanContext NetworkPage -SentinelProperty AutomationId
            }
            else {
                Test-SharedScanContext $page[1]
            }
            if ((Find-SidebarElement AutomationId ScanStatusText -Optional) -or
                (Find-SidebarElement AutomationId ScanProgressBar -Optional)) {
                throw "Successful completion must leave no scan message or progress on $($page[0])."
            }
            if ($page[0] -eq "Devices" -and
                (Find-SidebarElement AutomationId LastScanText).Current.Name -notmatch '^Scan duration \d') {
                throw "Devices must retain the completed scan duration."
            }
            if ($page[0] -eq "Overview" -and
                (Find-SidebarElement AutomationId OnlineDevicesText).Current.Name -ne "1") {
                throw "Overview must retain its online-device count after successful completion."
            }
        }
        Select-SidebarPage Devices "Search devices"
        $row = (Find-SidebarElement AutomationId ResultsList).FindFirst(
            [System.Windows.Automation.TreeScope]::Children,
            [System.Windows.Automation.PropertyCondition]::new(
                [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                [System.Windows.Automation.ControlType]::ListItem))
        if (-not $row) { throw 'The scan fixture has no device to open.' }
        $row.SetFocus()
        [SidebarReviewKeyboard]::Tap(0x0D)
        (Find-SidebarElement Name "Rename device").GetCurrentPattern(
            [System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        (Find-SidebarElement AutomationId DeviceNameInput).GetCurrentPattern(
            [System.Windows.Automation.ValuePattern]::Pattern).SetValue("Unsaved scan draft")
        Test-SharedScanContext "Back to devices" -Cancel
        Test-SharedScanContext "Back to devices"
        if ((Find-SidebarElement AutomationId DeviceNameInput).GetCurrentPattern(
                [System.Windows.Automation.ValuePattern]::Pattern).Current.Value -ne "Unsaved scan draft") {
            throw 'Scanning from Device Details must retain the selected device and unsaved name.'
        }
        (Find-SidebarElement Name "Back to devices").GetCurrentPattern(
            [System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        $search = (Find-SidebarElement AutomationId ResultSearchBox).GetCurrentPattern(
            [System.Windows.Automation.ValuePattern]::Pattern)
        $search.SetValue("fingvibe-no-matching-device")
        Start-Sleep -Milliseconds 200
        if ((Find-SidebarElement AutomationId ResultCountText).Current.Name -ne "Showing 0 of 1 devices") {
            throw "Filtered device counts must include the unfiltered total."
        }
        $search.SetValue("")
        [IO.File]::WriteAllText($scanHoldPath, "Hold the refresh until retained results have been observed.")
        (Find-SidebarElement AutomationId ScanButton).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        if (Find-SidebarElement AutomationId ScanButton -Optional) { throw "Scan LAN must be replaced, not left disabled, during refresh." }
        if ((Find-SidebarElement AutomationId ResultCountText).Current.Name -ne "Showing 1 device" -or
            (Find-SidebarElement AutomationId CancelButton).Current.HelpText -notlike "*Displaying retained results*") {
            throw "Refresh must retain the displayed devices and explain their status."
        }
        Select-SidebarPage Overview "Public IP"
        if ((Find-SidebarElement AutomationId ScanProgressText).Current.Name -notlike "Finding devices:*elapsed*") {
            throw "Live scan progress must remain visible after navigation."
        }
        (Find-SidebarElement Name "Cancel scan").GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        Wait-DeviceScan
        $null = Find-SidebarElement Name "Public IP"
        Select-SidebarPage Devices "Search devices"
        if ((Find-SidebarElement AutomationId ResultCountText).Current.Name -ne "Showing 1 device" -or
            (Find-SidebarElement AutomationId ScanStatusText).Current.Name -notlike "*cancelled*") {
            throw "Cancellation must preserve the displayed devices and report its outcome."
        }
        Remove-Item -LiteralPath $scanHoldPath
        [IO.File]::WriteAllText($scanHoldPath + ".progress", '{"Completed":2,"Total":1}')
        [IO.File]::WriteAllText($scanHoldPath, "Exercise explicit scan failure.")
        Select-SidebarPage Settings "Window backdrop"
        (Find-SidebarElement AutomationId ScanButton).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        Wait-DeviceScan
        $null = Find-SidebarElement Name "Window backdrop"
        if ((Find-SidebarElement AutomationId ScanStatusText).Current.Name -notlike "*Unable to scan*") {
            throw "A failed scan must retain its error instead of clearing the scan message."
        }
        Remove-Item -LiteralPath $scanHoldPath, ($scanHoldPath + ".progress")
        Select-SidebarPage Devices "Search devices"
        Remove-Item -LiteralPath $snapshotPath
        $null = New-Item -ItemType Directory -Path $snapshotPath
        try {
            (Find-SidebarElement AutomationId ScanButton).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
            Wait-DeviceScan
            Select-SidebarPage Overview "Public IP"
            if ((Find-SidebarElement AutomationId ScanStatusText).Current.Name -notlike "*latest-scan cache could not be updated*") {
                throw "A successful scan must preserve persistence errors across navigation."
            }
            Select-SidebarPage Devices "Search devices"
        }
        finally { Remove-Item -LiteralPath $snapshotPath }
        $filterExpander = (Find-SidebarElement AutomationId FilterExpander).GetCurrentPattern(
            [System.Windows.Automation.TogglePattern]::Pattern)
        $filterExpander.Toggle()
        Start-Sleep -Milliseconds 250
        $expanderElement = Find-SidebarElement AutomationId FilterExpander
        if ($expanderElement.Current.HelpText -ne "Expanded") {
            throw "The funnel must expose its expanded state."
        }
        foreach ($width in @($expandedWidth, 1000, 640)) {
            Set-SidebarWindowWidth $width
            $filters = @("ResultSearchBox", "InventoryStatusFilter", "FilterExpander", "TypeFilter",
                "OperatingSystemFilter", "VendorFilter", "PersonFilter", "RoomFilter", "PortsFilter") |
                ForEach-Object { Find-SidebarElement AutomationId $_ }
            for ($index = 0; $index -lt $filters.Count; $index++) {
                $bounds = $filters[$index].Current.BoundingRectangle
                if ($bounds.Width -le 0) {
                    $filters | ForEach-Object { Write-Host "$($_.Current.AutomationId): $($_.Current.BoundingRectangle)" }
                    Save-SidebarAppearance "filters-layout-failure"
                    throw "Filter '$($filters[$index].Current.AutomationId)' has no visible width at $width."
                }
                for ($other = 0; $other -lt $index; $other++) {
                    $intersection = [System.Windows.Rect]::Intersect($bounds, $filters[$other].Current.BoundingRectangle)
                    if (-not $intersection.IsEmpty -and $intersection.Width -gt 0 -and $intersection.Height -gt 0) {
                        throw "Device filters overlap at $width logical pixels."
                    }
                }
            }
        }
        $filterExpander.Toggle()
        Write-Host "Device success/navigation, refresh/cancellation, scan/save errors, filtered counts, and responsive filter bounds passed."
    }
    finally {
        try {
            if (Test-Path -LiteralPath $scanHoldPath) { Remove-Item -LiteralPath $scanHoldPath }
            if ($scan) { Wait-DeviceScan }
        }
        finally {
            if ($null -ne $snapshot) { [IO.File]::WriteAllBytes($snapshotPath, $snapshot) }
            elseif (Test-Path -LiteralPath $snapshotPath) { Remove-Item -LiteralPath $snapshotPath }
        }
    }
}

function Test-UnavailableScanTarget {
    $previous = $env:FINGVIBE_UI_REVIEW_NO_NETWORK
    $previousSnapshot = $env:FINGVIBE_UI_REVIEW_SNAPSHOT
    $failed = $true
    try {
        Stop-SidebarApp
        $env:FINGVIBE_UI_REVIEW_NO_NETWORK = '1'
        $env:FINGVIBE_UI_REVIEW_SNAPSHOT = Join-Path $fixtureDirectory 'no-network-snapshot.json'
        Start-SidebarApp
        Set-SidebarWindowWidth $expandedWidth
        Select-SidebarPage Network "No active IPv4 network"
        foreach ($page in @(
            @("Devices", "Search devices"), @("Overview", "Public IP"),
            @("Network", "No active IPv4 network"), @("People & rooms", "Search people and rooms"),
            @("Tools", "Speed test"), @("Settings", "Window backdrop")
        )) {
            Select-SidebarPage $page[0] $page[1]
            $context = Get-SidebarScanNetwork
            $scan = Find-SidebarElement AutomationId ScanButton
            if ($scan.Current.IsEnabled -or $scan.Current.Name -ne 'Scan LAN' -or
                $context.Freshness -notlike '*Connect to a LAN to scan*' -or
                (Find-SidebarElement AutomationId CancelButton -Optional)) {
                throw "Without a selected LAN, $($page[0]) must retain the disabled shared action and unavailable feedback."
            }
        }
        $failed = $false
    }
    finally {
        Invoke-UiRegressionCleanup -PrimaryFailed $failed -Steps @(
            { Stop-SidebarApp },
            {
                $env:FINGVIBE_UI_REVIEW_NO_NETWORK = $previous
                $env:FINGVIBE_UI_REVIEW_SNAPSHOT = $previousSnapshot
            },
            { Start-SidebarApp; Set-SidebarWindowWidth $expandedWidth; Wait-DeviceScan })
    }
}

function Test-ScanPresentation {
    $highContrast = $null
    $animations = $null
    $captureTopmost = $false
    try {
        if ($env:GITHUB_ACTIONS -eq "true") {
            $animations = [SidebarReviewKeyboard]::GetAnimations()
        }
        foreach ($theme in $UiReviewAppearanceThemes) {
            Set-SidebarWindowWidth $expandedWidth
            Select-SidebarPage Settings "Window backdrop"
            Set-UiReviewTheme -Root $root -Theme $theme
            Select-SidebarPage Devices "Search devices"
            $cases = @(@($expandedWidth, 5), @($expandedWidth, 90), @(640, 90), @(480, 90))
            if ($env:GITHUB_ACTIONS -eq "true" -and $theme -eq "Standard Dark") {
                $cases += @(@(640, 90, "NoAnimation"), @(640, 90, "HighContrast"))
            }
            foreach ($case in $cases) {
                if ($null -ne $animations) {
                    $animate = $case[2] -ne "NoAnimation"
                    [SidebarReviewKeyboard]::SetAnimations($animate)
                    if ([SidebarReviewKeyboard]::GetAnimations() -ne $animate) {
                        throw "The requested Windows animation preference did not activate."
                    }
                    Start-Sleep -Seconds 2
                }
                if ($case[2] -eq "HighContrast") {
                    $highContrast = [SidebarReviewKeyboard]::GetHighContrastFlags()
                    [SidebarReviewKeyboard]::SetHighContrastFlags($highContrast -bor 1)
                    if (([SidebarReviewKeyboard]::GetHighContrastFlags() -band 1) -eq 0) {
                        throw "High contrast did not activate."
                    }
                    Start-Sleep -Seconds 2
                }
                Set-SidebarWindowWidth $case[0]
                $scan = Find-SidebarElement AutomationId ScanButton
                if ($case[0] -ge 640 -and $case[1] -eq 90) {
                    Save-SidebarAppearance "scan-action-$theme-$($case[0])-$($case[2])"
                }
                [IO.File]::WriteAllText($scanHoldPath + ".progress",
                    ('{"Completed":' + $case[1] + ',"Total":100}'))
                [IO.File]::WriteAllText($scanHoldPath, "Hold synthetic progress for native geometry/pixel assertions.")
                $scan.SetFocus()
                Start-Sleep -Milliseconds 100
                $idleBounds = $scan.Current.BoundingRectangle
                $scan.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
                $cancel = Find-SidebarElement AutomationId CancelButton
                Start-Sleep -Milliseconds 400
                if ($cancel.Current.Name -ne "Cancel scan" -or -not $cancel.Current.IsEnabled -or
                    (Find-SidebarElement AutomationId ScanButton -Optional)) {
                    throw "Exactly one usable scan action must be visible while scanning."
                }
                $cancelBounds = $cancel.Current.BoundingRectangle
                if ([Math]::Abs($idleBounds.Left - $cancelBounds.Left) -gt $scale -or
                    [Math]::Abs($idleBounds.Top - $cancelBounds.Top) -gt $scale -or
                    [Math]::Abs($idleBounds.Width - $cancelBounds.Width) -gt $scale) {
                    throw "Scan LAN and Cancel scan must share one fixed position and width. Idle=$idleBounds; active=$cancelBounds; theme=$theme; case=$case."
                }
                $cancelLabel = $cancel.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
                    [System.Windows.Automation.PropertyCondition]::new(
                        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                        [System.Windows.Automation.ControlType]::Text))
                if ($cancelLabel -and -not $cancelLabel.Current.IsOffscreen -and
                    $cancelLabel.Current.BoundingRectangle.Width -gt 0 -and
                    $cancelBounds.Width - $cancelLabel.Current.BoundingRectangle.Width -gt 64 * $scale) {
                    throw "The title-bar action must fit its Stop scan label instead of reserving empty width. Action=$cancelBounds; label=$($cancelLabel.Current.BoundingRectangle); case=$case."
                }
                $bar = Find-SidebarElement AutomationId ScanProgressBar
                $value = $bar.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).Current
                if ($value.Value -ne $case[1] -or $value.Maximum -ne 100) {
                    throw "The native progress indicator must preserve the fixture's exact measured fraction."
                }
                $menu = Find-SidebarElement AutomationId ScanNetworkMenuButton
                $statusBounds = (Find-SidebarElement AutomationId ScanProgressText).Current.BoundingRectangle
                $barBounds = $bar.Current.BoundingRectangle
                $windowBounds = Get-UiReviewWindowBounds $windowHandle
                foreach ($bounds in @($menu.Current.BoundingRectangle, $statusBounds, $barBounds, $cancelBounds)) {
                    if (-not $root.Current.BoundingRectangle.Contains($bounds)) {
                        throw "Scan context, action and progress must not clip at $($case[0]) DIPs."
                    }
                }

                if ($menu.Current.IsEnabled -or -not $cancelBounds.Contains($barBounds) -or
                    $statusBounds.Top -lt $cancelBounds.Bottom -or
                    $cancel.Current.HelpText -notlike "Finding devices:*$($case[1])*elapsed*") {
                    throw "Border progress must surround Stop scan, lock the network menu and keep stage detail in the page and action help. Action=$cancelBounds; border=$barBounds; page=$statusBounds; menu enabled=$($menu.Current.IsEnabled); help=$($cancel.Current.HelpText)."
                }
                Test-TitleBarLayout
                if ($case[0] -ge 640) {
                    $path = Join-Path $ScreenshotDirectory "scan-$theme-$($case[0])-$($case[1])-$($case[2]).png"
                    if ($env:GITHUB_ACTIONS -eq "true") {
                        # Contrast changes can raise the runner's console over the foreground app.
                        if (-not [UiReviewNativeWindow]::SetWindowPos(
                                $windowHandle, [IntPtr]::new(-1), 0, 0, 0, 0, 0x0053)) {
                            throw [System.ComponentModel.Win32Exception]::new()
                        }
                        $captureTopmost = $true
                        Start-Sleep -Milliseconds 250
                    }
                    Focus-SidebarWindow
                    (Find-SidebarElement AutomationId TitleBarAppearanceButton).SetFocus()
                    Save-UiReviewWindowScreenshot $windowHandle $path
                    $bitmap = [System.Drawing.Bitmap]::new($path)
                    try {
                        $left = $barBounds.Left - $windowBounds.Left
                        $top = $barBounds.Top - $windowBounds.Top
                        $points = @(
                            for ($x = 7; $x -lt $barBounds.Width / $scale - 7; $x++) {
                                ,@([int]($left + $x * $scale), [int]($top + 2 * $scale))
                                ,@([int]($left + $x * $scale), [int]($top + $barBounds.Height - 3 * $scale))
                            }
                            for ($y = 7; $y -lt $barBounds.Height / $scale - 7; $y++) {
                                ,@([int]($left + 2 * $scale), [int]($top + $y * $scale))
                                ,@([int]($left + $barBounds.Width - 3 * $scale), [int]($top + $y * $scale))
                            }
                        )
                        $painted = 0
                        foreach ($point in $points) {
                            $pixel = $bitmap.GetPixel($point[0], $point[1])
                            $insideX = [int][Math]::Max($left + 5 * $scale, [Math]::Min($point[0], $left + $barBounds.Width - 6 * $scale))
                            $insideY = [int][Math]::Max($top + 5 * $scale, [Math]::Min($point[1], $top + $barBounds.Height - 6 * $scale))
                            $inside = $bitmap.GetPixel($insideX, $insideY)
                            $difference = [Math]::Abs([int]$pixel.R - $inside.R) +
                                [Math]::Abs([int]$pixel.G - $inside.G) + [Math]::Abs([int]$pixel.B - $inside.B)
                            if ($difference -gt 60) { $painted++ }
                        }
                        $fraction = $painted / [double]$points.Count
                        # One indicator: only the ~15% travelling highlight while animating, otherwise the static fill.
                        $expected = if ($case[2]) { $case[1] / 100.0 } else { 0.15 }
                        if ($fraction -lt $expected - 0.12 -or $fraction -gt $expected + 0.15) {
                            throw "The rendered border must show only the travelling highlight while animating, or the static $($case[1]) percent fill without motion; measured $fraction."
                        }
                        Start-Sleep -Milliseconds 650
                        $nextPath = Join-Path $ScreenshotDirectory "scan-next-$theme-$($case[0])-$($case[1])-$($case[2]).png"
                        Save-UiReviewWindowScreenshot $windowHandle $nextPath
                        $next = [System.Drawing.Bitmap]::new($nextPath)
                        try {
                            $changed = @($points | Where-Object {
                                $bitmap.GetPixel($_[0], $_[1]).ToArgb() -ne $next.GetPixel($_[0], $_[1]).ToArgb()
                            }).Count
                            if (($case[2] -and $changed -ne 0) -or (-not $case[2] -and $changed -eq 0)) {
                                throw "The border highlight must travel normally and remain static with reduced motion/high contrast; changed=$changed."
                            }
                        }
                        finally { $next.Dispose() }
                    }
                    finally { $bitmap.Dispose() }
                    if ($captureTopmost) {
                        if (-not [UiReviewNativeWindow]::SetWindowPos(
                                $windowHandle, [IntPtr]::new(-2), 0, 0, 0, 0, 0x0053)) {
                            throw [System.ComponentModel.Win32Exception]::new()
                        }
                        $captureTopmost = $false
                    }
                }
                else {
                    Write-Host "480-DIP scan geometry/value/focus assertions enabled; capture helper requires at least 640 physical pixels."
                }
                $cancel.SetFocus()
                [SidebarReviewKeyboard]::Tap(0x20)
                Wait-DeviceScan
                $restored = Find-SidebarElement AutomationId ScanButton
                if (-not $restored.Current.HasKeyboardFocus -or
                    (Find-SidebarElement AutomationId ScanProgressBar -Optional) -or
                    (Find-SidebarElement AutomationId CancelButton -Optional)) {
                    throw "Cancellation must restore keyboard focus and clear active progress/action presentation."
                }
                Remove-Item -LiteralPath $scanHoldPath, ($scanHoldPath + ".progress")
                if ($null -ne $highContrast) {
                    [SidebarReviewKeyboard]::SetHighContrastFlags($highContrast)
                    $highContrast = $null
                    Start-Sleep -Seconds 2
                }
            }
        }
        Write-Host "Title-bar action, rendered low/90% border progress, motion/static borders, cancellation/focus and narrow layouts passed in every theme."
    }
    finally {
        if ($null -ne $highContrast) { [SidebarReviewKeyboard]::SetHighContrastFlags($highContrast) }
        if ($null -ne $animations) { [SidebarReviewKeyboard]::SetAnimations($animations) }
        if (Test-Path -LiteralPath $scanHoldPath) { Remove-Item -LiteralPath $scanHoldPath }
        if (Test-Path -LiteralPath ($scanHoldPath + ".progress")) { Remove-Item -LiteralPath ($scanHoldPath + ".progress") }
        if ($captureTopmost -and -not [UiReviewNativeWindow]::SetWindowPos(
                $windowHandle, [IntPtr]::new(-2), 0, 0, 0, 0, 0x0053)) {
            throw [System.ComponentModel.Win32Exception]::new()
        }
        Wait-DeviceScan
    }
}

function Assert-ScaledScanAction([System.Windows.Rect] $NormalTextBounds, [int] $Width) {
    $scan = Find-SidebarElement AutomationId ScanButton
    $text = $scan.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text))
    $bounds = $scan.Current.BoundingRectangle
    $textBounds = if ($text) { $text.Current.BoundingRectangle } else { [System.Windows.Rect]::Empty }
    if ($Width -le 640) {
        if ($scan.Current.Name -ne 'Scan LAN' -or -not $scan.Current.IsEnabled -or
            -not $root.Current.BoundingRectangle.Contains($bounds) -or
            [string]::IsNullOrWhiteSpace($scan.Current.HelpText) -or
            ($text -and -not $text.Current.IsOffscreen -and $textBounds.Width -gt 0)) {
            throw 'The compact scaled title-bar action must retain its full accessible name/help without a clipped label.'
        }
        return
    }
    if ($scan.Current.Name -ne 'Scan LAN' -or -not $scan.Current.IsEnabled -or
        -not $root.Current.BoundingRectangle.Contains($bounds) -or
        -not $text -or $text.Current.IsOffscreen -or $text.Current.Name -ne 'Scan LAN' -or
        $textBounds.IsEmpty -or $textBounds.Width -le 0 -or $textBounds.Height -le 0 -or
        -not $bounds.Contains($textBounds) -or
        $textBounds.Height -le $NormalTextBounds.Height -or $textBounds.Width -le $NormalTextBounds.Width) {
        Save-SidebarAppearance "scan-action-text-scale-failure-$Width"
        throw "The scaled Scan LAN label must grow without clipping at $Width DIPs. Baseline text=$NormalTextBounds; text=$textBounds; action=$bounds; window=$($root.Current.BoundingRectangle)."
    }
}

function Test-ScanTextScaling {
    if ($env:GITHUB_ACTIONS -ne 'true') {
        Write-Host 'System text-scale checks require a disposable GitHub Actions desktop.'
        return
    }
    Set-SidebarWindowWidth $expandedWidth
    Select-SidebarPage Overview "Public IP"
    $normalScan = Find-SidebarElement AutomationId ScanButton
    $textCondition = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    $normalText = Find-UiRegressionElement -Container { $normalScan } -Condition $textCondition -Description 'unscaled Scan LAN label'
    $normalTextBounds = $normalText.Current.BoundingRectangle
    $settings = [Windows.UI.ViewManagement.UISettings, Windows.UI.ViewManagement, ContentType = WindowsRuntime]::new()
    $originalScale = $settings.TextScaleFactor
    $key = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey('Software\Microsoft\Accessibility')
    $originalValue = $key.GetValue('TextScaleFactor', $null)
    $originalKind = if ($null -ne $originalValue) { $key.GetValueKind('TextScaleFactor') } else { $null }
    $failed = $true
    try {
        Stop-SidebarApp
        $key.SetValue('TextScaleFactor', 200, [Microsoft.Win32.RegistryValueKind]::DWord)
        [SidebarReviewKeyboard]::NotifyTextScaleChanged()
        $null = Wait-UiRegressionState -Description 'effective Windows text scale of 200 percent' -Condition {
            [Math]::Abs($settings.TextScaleFactor - 2) -lt 0.01
        }
        Start-SidebarApp
        Wait-DeviceScan
        foreach ($width in @($expandedWidth, 640, 480)) {
            Set-SidebarWindowWidth $width
            Assert-ScaledScanAction -NormalTextBounds $normalTextBounds -Width $width
            Test-TitleBarLayout
            Test-SharedScanContext OverviewPage -SentinelProperty AutomationId -Cancel
            if ($width -eq 640) { Save-SidebarAppearance 'scan-action-text-scale-200' }
        }
        $failed = $false
    }
    finally {
        Invoke-UiRegressionCleanup -PrimaryFailed $failed -Steps @(
            { Stop-SidebarApp },
            {
                if ($null -eq $originalValue) { $key.DeleteValue('TextScaleFactor', $false) }
                else { $key.SetValue('TextScaleFactor', $originalValue, $originalKind) }
                [SidebarReviewKeyboard]::NotifyTextScaleChanged()
                $null = Wait-UiRegressionState -Description 'restored Windows text scale' -Condition {
                    [Math]::Abs($settings.TextScaleFactor - $originalScale) -lt 0.01
                }
            },
            { $key.Dispose() },
            { Start-SidebarApp; Set-SidebarWindowWidth $expandedWidth; Wait-DeviceScan })
    }
}
