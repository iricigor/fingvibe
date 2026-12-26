# Sidebar feature helpers: Settings and preference readiness, scan flows and People/Rooms.
& {
    $navigationAst = [Management.Automation.Language.Parser]::ParseFile(
        (Join-Path $PSScriptRoot 'UiRegression\Sidebar.Navigation.Helpers.ps1'), [ref]$null, [ref]$null)
    $contentInset = $navigationAst.Find({
        param($node)
        $node -is [Management.Automation.Language.FunctionDefinitionAst] -and
            $node.Name -eq 'Test-SidebarContentInset'
    }, $true)
    Invoke-Expression $contentInset.Extent.Text
    $scale = 1
    function Find-SidebarElement {
        param($Property, $Value)
        Assert-Regression ($Property -eq 'AutomationId' -and $Value -eq 'NavigationResizeGrip') `
            'Content inset must retain the navigation divider geometry.'
        return [pscustomobject]@{ Current = @{ BoundingRectangle = [Windows.Rect]::new(198, 0, 4, 700) } }
    }
    $title = [pscustomobject]@{ Current = @{
        Name = 'Tools'; AutomationId = 'ToolsPageTitle'; IsOffscreen = $false
        BoundingRectangle = [Windows.Rect]::new(284, 20, 120, 40)
    } }
    $section = [pscustomobject]@{ Current = @{
        Name = 'Tools'; AutomationId = 'ToolsSectionHeading'; IsOffscreen = $false
        BoundingRectangle = [Windows.Rect]::new(224, 100, 120, 30)
    } }
    $root = [pscustomobject]@{
        Current = @{ BoundingRectangle = [Windows.Rect]::new(0, 0, 1280, 720) }
        Peers = @($title, $section)
    }
    $root | Add-Member ScriptMethod FindAll {
        param($Scope, $Match)
        Assert-Regression ($Scope -eq [Windows.Automation.TreeScope]::Descendants) `
            'Content inset must find real descendant title peers.'
        $conditions = $Match.GetConditions()
        Assert-Regression ($conditions[1].Value -eq [Windows.Automation.ControlType]::Text.Id) `
            'Content inset must still require a text peer.'
        $property = if ($conditions[0].Property -eq [Windows.Automation.AutomationElement]::AutomationIdProperty) {
            'AutomationId'
        } else { 'Name' }
        return @($this.Peers | Where-Object { $_.Current[$property] -eq $conditions[0].Value })
    }
    Test-SidebarContentInset Tools
    $root.Peers = @($section)
    Assert-RegressionFailure { Test-SidebarContentInset Tools } "*got 0*"
    $root.Peers = @($title, $title)
    Assert-RegressionFailure { Test-SidebarContentInset Tools } "*got 2*"
    $root.Peers = @($title)
    $title.Current.BoundingRectangle = [Windows.Rect]::new(300, 20, 120, 40)
    Assert-RegressionFailure { Test-SidebarContentInset Tools } "*got 100*"
    $title.Current.Name = 'Network'
    $title.Current.BoundingRectangle = [Windows.Rect]::new(284, 20, 120, 40)
    Test-SidebarContentInset Network
}
& {
    $equipmentAst = [Management.Automation.Language.Parser]::ParseFile(
        (Join-Path $PSScriptRoot 'EquipmentActivity.Ui.Tests.ps1'), [ref]$null, [ref]$null)
    $lookup = $equipmentAst.Find({
        param($node)
        $node -is [Management.Automation.Language.CommandAst] -and
            $node.GetCommandName() -eq 'Wait-UiRegressionState' -and
            $node.Extent.Text.Contains('"Equipment person list row"')
    }, $true)
    $conditionIndex = @($lookup.CommandElements.Extent.Text).IndexOf('-Condition')
    $findRow = $lookup.CommandElements[$conditionIndex + 1].ScriptBlock.GetScriptBlock()
    $stripName = [pscustomobject]@{ Current = @{ Name = 'Equipment person' } }
    function Find-Equipment([string] $Id, [switch] $ByName) { return $stripName }
    $row = [pscustomobject]@{ PersonName = 'Equipment person' }
    $row | Add-Member ScriptMethod FindFirst {
        param($Scope, $Match)
        if ($Match.Value -ceq $this.PersonName) { return [pscustomobject]@{ Name = $this.PersonName } }
    }
    $people = [pscustomobject]@{ Rows = @($row) }
    $people | Add-Member ScriptMethod FindAll {
        param($Scope, $Match)
        Assert-Regression ($Match.Value -eq [Windows.Automation.ControlType]::ListItem.Id) 'Equipment lookup must enumerate actual management rows.'
        return $this.Rows
    }
    $previousRoot = $script:root
    try {
        $script:root = [pscustomobject]@{ People = $people }
        $script:root | Add-Member ScriptMethod FindFirst {
            param($Scope, $Match)
            Assert-Regression ($Match -is [Windows.Automation.AndCondition]) 'A repeated summary-strip name must not satisfy equipment row lookup.'
            $conditions = $Match.GetConditions()
            Assert-Regression ($conditions.Count -eq 2 -and $conditions[0].Value -ceq 'People' -and
                $conditions[1].Value -eq [Windows.Automation.ControlType]::List.Id) 'Equipment lookup must scope names to the People list.'
            return $this.People
        }
        $Name = 'Equipment person'
        Assert-Regression ((& $findRow) -eq $row) 'Equipment details must open the management row rather than the summary strip.'
        $Name = 'Missing person'
        Assert-Regression ($null -eq (& $findRow)) 'A different person must not satisfy equipment navigation.'
        $script:root.People = $null
        Assert-Regression ($null -eq (& $findRow)) 'Equipment navigation must wait until the People list exists.'
    }
    finally { $script:root = $previousRoot }
}
foreach ($textScale in @(1, 2, 3)) {
    foreach ($dpiScale in @(1, 1.5, 2)) {
        $header = 40 + 56 * $textScale
        $tile = 24 + 28 * $textScale
        $placeholder = Get-RoomMapConnectionProbe 128 $false $textScale $dpiScale
        Assert-Regression ($placeholder.Offset -eq ($header + 26) * $dpiScale) `
            'Unresolved gateway probes must remain below the placeholder entry.'
        $alone = Get-RoomMapConnectionProbe (($header + $tile + 16) * $dpiScale) $true $textScale $dpiScale
        Assert-Regression ($alone.Offset -eq ($header + $tile / 2 + 4) * $dpiScale) `
            'A gateway without sibling devices must probe below its entry.'
        $rootHeight = ($header + 5 * ($tile + 8) + $tile + 16) * $dpiScale
        $resolved = Get-RoomMapConnectionProbe $rootHeight $true $textScale $dpiScale
        $entry = $rootHeight - (16 + $tile / 2) * $dpiScale
        Assert-Regression ($resolved.Length -ge 40 * $dpiScale -and
            $resolved.Offset + $resolved.Length -eq $entry - 4 * $dpiScale) `
            'A lower gateway must probe the solid trunk above its entry, not the dashed no-room link below.'
    }
}
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
public static class AppearanceReviewPicker
{
    public static readonly List<string> Paths = new List<string>();
    public static void Choose(IntPtr dialog, string path) { Paths.Add(path); }
}
'@
foreach ($pickerCase in @('save', 'relative-save', 'cancel', 'wrong-folder')) {
    & {
        $appearanceAst = [Management.Automation.Language.Parser]::ParseFile(
            (Join-Path $PSScriptRoot 'UiRegression\Sidebar.Appearance.Helpers.ps1'), [ref]$null, [ref]$null)
        $selectPath = $appearanceAst.Find({
            param($node)
            $node -is [Management.Automation.Language.FunctionDefinitionAst] -and
                $node.Name -eq 'Select-AppearancePickerPath'
        }, $true)
        . ([scriptblock]::Create($selectPath.Extent.Text))
        [AppearanceReviewPicker]::Paths.Clear()
        $pickerState = @{ Reads = 0 }
        $exportPath = if ($pickerCase -eq 'relative-save') { 'artifacts\native\sidebar\Room map.png' }
            else { 'C:\export artifacts\Room map.png' }
        $expectedPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($exportPath)
        $expectedFolder = [IO.Path]::GetDirectoryName($expectedPath)
        $pickerDialog = [pscustomobject]@{ Current = @{ NativeWindowHandle = 42 } }
        $pickerDialog | Add-Member ScriptMethod FindFirst {
            param($Scope, $Match)
            if ($Match -is [System.Windows.Automation.PropertyCondition]) {
                return [pscustomobject]@{ Current = @{ Name = 'Room map'; ClassName = 'Edit' } }
            }
            $conditions = $Match.GetConditions()
            Assert-Regression ($conditions.Count -eq 2 -and $conditions[0].Value -eq '1001' -and
                $conditions[1].Value -eq 'ToolbarWindow32') `
                'Picker navigation must distinguish the address toolbar from the filename edit sharing ID 1001.'
            $pickerState.Reads++
            $address = if ($pickerState.Reads -lt 3 -or $pickerCase -eq 'wrong-folder') { 'C:\old folder' }
                else { $expectedFolder }
            return [pscustomobject]@{ Current = @{ Name = "Address: $address" } }
        }
        function Wait-UiRegressionState([scriptblock] $Condition, [string] $Description) {
            foreach ($attempt in 1..3) {
                Assert-Regression ([AppearanceReviewPicker]::Paths.Count -eq 1) `
                    'The file name must not be submitted before folder navigation completes.'
                if (& $Condition) { return }
            }
            throw "Timed out waiting for $Description."
        }
        if ($pickerCase -eq 'cancel') {
            Select-AppearancePickerPath $pickerDialog $null
            Assert-Regression ([AppearanceReviewPicker]::Paths.Count -eq 1 -and
                -not [AppearanceReviewPicker]::Paths[0] -and $pickerState.Reads -eq 0) `
                'Picker cancellation must not navigate or submit a file name.'
        }
        elseif ($pickerCase -eq 'wrong-folder') {
            Assert-RegressionFailure {
                Select-AppearancePickerPath $pickerDialog 'C:\export artifacts\Room map.png'
            } '*Timed out*native picker fixture folder*'
            Assert-Regression ([AppearanceReviewPicker]::Paths.Count -eq 1) `
                'Failed folder navigation must not save into the previous folder.'
        }
        else {
            Select-AppearancePickerPath $pickerDialog $exportPath
            Assert-Regression ([AppearanceReviewPicker]::Paths.Count -eq 2 -and
                [AppearanceReviewPicker]::Paths[0] -eq "$expectedFolder\" -and
                [AppearanceReviewPicker]::Paths[1] -eq 'Room map.png' -and $pickerState.Reads -eq 3) `
                'Native pickers must navigate to the destination before submitting only the leaf file name.'
        }
    }
}
& {
    $peopleRoomsAst = [Management.Automation.Language.Parser]::ParseFile(
        (Join-Path $PSScriptRoot 'UiRegression\Sidebar.PeopleRooms.Helpers.ps1'), [ref]$null, [ref]$null)
    $scaleFunction = $peopleRoomsAst.Find({
        param($node)
        $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq 'Test-RoomMapScale'
    }, $true)
    $cleanup = $scaleFunction.Find({
        param($node)
        $node -is [Management.Automation.Language.CommandAst] -and $node.GetCommandName() -eq 'Invoke-UiRegressionCleanup'
    }, $true)
    $state = @{ Restarts = 0; FailClose = $true }
    function Stop-SidebarApp { if ($state.FailClose) { throw 'forced cleanup required' } }
    function Start-SidebarApp { $state.Restarts++ }
    function Set-SidebarWindowWidth {}
    $savedInventory = $env:FINGVIBE_UI_REVIEW_INVENTORY
    try {
        $env:FINGVIBE_UI_REVIEW_INVENTORY = 'room-map-fixture'
        $roomMapFailure = 'native picker fixture folder'
        Assert-RegressionFailure {
            try { throw $roomMapFailure }
            finally { Invoke-Expression $cleanup.Extent.Text }
        } 'native picker fixture folder'
        Assert-Regression ($env:FINGVIBE_UI_REVIEW_INVENTORY -eq $savedInventory -and $state.Restarts -eq 0) `
            'Export failure must survive failed close, restore the fixture environment and not launch another app.'
        $roomMapFailure = $null
        Assert-RegressionFailure { Invoke-Expression $cleanup.Extent.Text } 'forced cleanup required'
        $state.FailClose = $false
        Invoke-Expression $cleanup.Extent.Text
        Assert-Regression ($state.Restarts -eq 2) 'Normal completion must restore the original app even when close fails.'
    }
    finally { $env:FINGVIBE_UI_REVIEW_INVENTORY = $savedInventory }
}
& {
    $settingsAst = [Management.Automation.Language.Parser]::ParseFile(
        (Join-Path $PSScriptRoot 'UiRegression\Sidebar.Settings.Helpers.ps1'), [ref]$null, [ref]$null)
    $position = $settingsAst.Find({
        param($node)
        $node -is [Management.Automation.Language.CommandAst] -and
            $node.GetCommandName() -eq 'Show-UiRegressionScrollTargets' -and
            $node.Extent.Text.Contains('"scaled Settings $id"')
    }, $true)
    $targetParameter = $position.CommandElements | Where-Object {
        $_ -is [Management.Automation.Language.CommandParameterAst] -and $_.ParameterName -eq 'GetTargets'
    }
    $targetIndex = $position.CommandElements.IndexOf($targetParameter)
    $getTargets = $position.CommandElements[$targetIndex + 1].ScriptBlock.GetScriptBlock()
    $summaryCondition = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'AppearanceSummary')
    $condition = $summaryCondition
    $target = [pscustomobject]@{}
    $root = [pscustomobject]@{}
    $root | Add-Member ScriptMethod FindFirst {
        param($Scope, [System.Windows.Automation.Condition] $Match)
        Assert-Regression ($Match.Value -eq 'AppearanceSummary') 'Scaled Settings lookup must retain its UIA condition inside nested waits.'
        return $target
    }
    $found = Wait-UiRegressionState -Description 'scaled Settings target callback' -Condition { & $getTargets }
    Assert-Regression ($found -eq $target) 'The actual scaled Settings callback must survive the shared wait scope.'
}
& {
    $identityAst = [Management.Automation.Language.Parser]::ParseFile(
        (Join-Path $PSScriptRoot 'BuildIdentity.Ui.Tests.ps1'), [ref]$null, [ref]$null)
    $readiness = $identityAst.Find({
        param($node)
        $node -is [Management.Automation.Language.CommandAst] -and
            $node.GetCommandName() -eq 'Wait-UiRegressionState' -and
            $node.Extent.Text.Contains('"$id visible in high contrast"')
    }, $true)
    $positioning = $identityAst.Find({
        param($node)
        $node -is [Management.Automation.Language.CommandAst] -and
            $node.GetCommandName() -eq 'Show-UiRegressionScrollTargets' -and
            $node.Extent.Text.Contains('"high-contrast preference')
    }, $true)
    Assert-Regression ($null -ne $positioning) 'High-contrast preferences must be scrolled into the Settings viewport before waiting.'
    Assert-Regression ($null -ne $readiness) 'High-contrast preferences must wait for actual rendered visibility after expanding.'
    $preferenceCondition = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'CompactRowsSwitch')
    $preferencePeer = [pscustomobject]@{ Current = [pscustomobject]@{
        IsOffscreen = $true; BoundingRectangle = [System.Windows.Rect]::new(0, 0, 100, 30)
    } }
    $state = @{ Lookups = 0; Positioned = $false }
    $settingsViewport = [pscustomobject]@{}
    function Show-UiRegressionScrollTargets {
        param($Description, $GetViewport, $GetWindow, $GetTargets)
        Assert-Regression ((& $GetViewport) -eq $settingsViewport -and
            (& $GetWindow) -eq $script:root -and (& $GetTargets) -eq $preferencePeer) `
            'High-contrast preferences must be positioned inside Settings, not the whole window.'
        $state.Positioned = $true
    }
    $previousRoot = $script:root
    try {
        $script:root = [pscustomobject]@{}
        $script:root | Add-Member ScriptMethod FindFirst {
            param($Scope, [System.Windows.Automation.Condition] $Match)
            if ($Match.Value -eq 'SettingsPage') { return $settingsViewport }
            Assert-Regression ($Match.Value -eq 'CompactRowsSwitch') 'High-contrast readiness must retain the preference identity inside the wait.'
            $state.Lookups++
            $preferencePeer.Current.IsOffscreen = -not $state.Positioned -or $state.Lookups -lt 3
            return $preferencePeer
        }
        Invoke-Expression $positioning.Extent.Text
        $found = Invoke-Expression $readiness.Extent.Text
        Assert-Regression ($found -eq $preferencePeer -and $state.Lookups -eq 3) 'Preference readiness must await the expanded content layout, not merely its peer.'
    }
    finally { $script:root = $previousRoot }
}
& {
    $controlsAst = [Management.Automation.Language.Parser]::ParseFile(
        (Join-Path $PSScriptRoot 'UiRegression\Sidebar.Controls.Helpers.ps1'), [ref]$null, [ref]$null)
    $showSection = $controlsAst.Find({
        param($node)
        $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq 'Show-SettingsSection'
    }, $true)
    . ([scriptblock]::Create($showSection.Extent.Text))
    function Expand-UiReviewSettingsSection {}
    function Start-Sleep {}
    function Save-SidebarAppearance { throw 'clipped Settings target' }
    $scale = 1
    $scroll = [pscustomobject]@{ Current = [pscustomobject]@{
        VerticallyScrollable = $true; VerticalScrollPercent = 0
    } }
    $scroll | Add-Member ScriptMethod SetScrollPercent { param($Horizontal, $Percent) $this.Current.VerticalScrollPercent = $Percent }
    $page = [pscustomobject]@{ Current = [pscustomobject]@{
        IsOffscreen = $false; BoundingRectangle = [System.Windows.Rect]::new(249, -72, 999, 876)
    } }
    $page | Add-Member ScriptMethod GetCurrentPattern { param($Pattern) return $scroll }
    $target = [pscustomobject]@{ Current = [pscustomobject]@{
        IsOffscreen = $false; BoundingRectangle = [System.Windows.Rect]::new(266, 552, 965, 19)
    } }
    $root = [pscustomobject]@{ Current = [pscustomobject]@{
        IsOffscreen = $false; BoundingRectangle = [System.Windows.Rect]::new(0, 116, 1280, 720)
    } }
    $root | Add-Member ScriptMethod FindFirst { param($Scope, $Condition) return $target }
    function Find-SidebarElement { return $page }
    Show-SettingsSection AppearanceSaveStatus
    Assert-Regression ($scroll.Current.VerticalScrollPercent -eq 100) `
        'A visible final Appearance status must be accepted at the scroll limit without requiring the unrelated Reset columns button.'
    $target.Current.BoundingRectangle = [System.Windows.Rect]::new(266, 800, 965, 40)
    Assert-RegressionFailure { Show-SettingsSection AppearanceSaveStatus } 'clipped Settings target'
}
Add-Type -TypeDefinition @'
public static class SidebarReviewKeyboard
{
    public static int Taps;
    public static void Tap(int key) { Taps++; }
    public static void MoveTo(int x, int y) {}
}
'@
foreach ($case in @('rounded', 'square', 'gap', 'unreadable')) {
    & {
        . (Join-Path $PSScriptRoot 'UiRegression\Sidebar.Navigation.Helpers.ps1')
        $ScreenshotDirectory = Join-Path ([IO.Path]::GetTempPath()) "fingvibe-caption-pixels-$([Guid]::NewGuid().ToString('N'))"
        $null = New-Item -ItemType Directory -Path $ScreenshotDirectory
        $scale = 1
        $windowHandle = [IntPtr]::Zero
        function Find-SidebarElement($Property, $Value) {
            $bounds = if ($Value -eq 'TitleBarAppName') { [System.Windows.Rect]::new(0, 0, 80, 18) }
                else { [System.Windows.Rect]::new(10, 20, 46, 40) }
            return [pscustomobject]@{ Current = [pscustomobject]@{
                BoundingRectangle = $bounds
            } }
        }
        function Get-UiReviewWindowBounds($Handle) { return [System.Windows.Rect]::new(0, 0, 100, 80) }
        function Save-SidebarAppearance([string] $Name) {
            $bitmap = [Drawing.Bitmap]::new(100, 80)
            $graphics = [Drawing.Graphics]::FromImage($bitmap)
            $background = if ($case -eq 'unreadable') { [Drawing.Color]::FromArgb(32, 36, 42) }
                else { [Drawing.Color]::FromArgb(236, 239, 243) }
            try {
                $graphics.Clear($background)
                $graphics.DrawString('FingVibe', [Drawing.SystemFonts]::DefaultFont, [Drawing.Brushes]::Black, 0, 0)
                if ($Name.EndsWith('-hover')) {
                    $graphics.FillRectangle([Drawing.Brushes]::Red, 10, 20, 46, 40)
                    if ($case -ne 'square') {
                        $bitmap.SetPixel(10, 20, $background)
                        $bitmap.SetPixel(11, 21, [Drawing.Color]::FromArgb(236, 237, 240))
                    }
                    if ($case -eq 'gap') { $bitmap.SetPixel(33, 58, $background) }
                }
                $bitmap.Save((Join-Path $ScreenshotDirectory "$Name.png"))
            }
            finally { $graphics.Dispose(); $bitmap.Dispose() }
        }
        try {
            if ($case -eq 'rounded') { Test-TitleBarCaptionHover 'caption' }
            elseif ($case -eq 'unreadable') {
                Assert-RegressionFailure { Test-TitleBarCaptionHover 'caption' } '*4.5:1 contrast*'
            }
            else {
                Assert-RegressionFailure { Test-TitleBarCaptionHover 'caption' } '*rounded transparent corner*'
            }
        }
        finally { Remove-Item -LiteralPath $ScreenshotDirectory -Recurse -Force }
    }
}
foreach ($case in @('completed', 'cancelled', 'hidden', 'missing', 'name')) {
    & {
        . (Join-Path $PSScriptRoot 'UiRegression\Sidebar.Scans.Helpers.ps1')
        $scanHoldPath = Join-Path ([IO.Path]::GetTempPath()) "fingvibe-scan-context-$([Guid]::NewGuid().ToString('N')).hold"
        $state = @{ Finished = $false; ContextChecks = 0 }
        [SidebarReviewKeyboard]::Taps = 0
        $page = [pscustomobject]@{ Current = [pscustomobject]@{
            IsOffscreen = $false
            BoundingRectangle = [pscustomobject]@{ IsEmpty = $false; Width = 900; Height = 600 }
        } }
        $heading = [pscustomobject]@{ Current = [pscustomobject]@{
            IsOffscreen = $false
            BoundingRectangle = [pscustomobject]@{ IsEmpty = $false; Width = 100; Height = 30 }
        } }
        $selection = [pscustomobject]@{}
        $selection | Add-Member ScriptMethod GetSelection { return @([pscustomobject]@{ Current = @{ Name = 'Review LAN' } }) }
        $picker = [pscustomobject]@{ Current = [pscustomobject]@{ IsEnabled = $true } }
        $picker | Add-Member ScriptMethod GetCurrentPattern { param($Pattern) return [pscustomobject]@{ Current = $selection } }
        $scan = [pscustomobject]@{ Current = [pscustomobject]@{ IsEnabled = $true; HasKeyboardFocus = $true } }
        $scan | Add-Member ScriptMethod SetFocus {}
        $cancelControl = [pscustomobject]@{ Current = [pscustomobject]@{ IsEnabled = $true; HasKeyboardFocus = $true } }
        function Focus-SidebarWindow {}
        function Get-SidebarScanNetwork { return [pscustomobject]@{ Network = 'Review LAN' } }
        function Wait-UiRegressionState {
            param($Condition, $Description)
            $result = & $Condition
            if (-not $result) { throw "Missing $Description." }
            return $result
        }
        function Wait-DeviceScan {
            $state.Finished = $true
            $heading.Current.IsOffscreen = $case -ne 'name'
            $page.Current.IsOffscreen = $case -eq 'hidden'
        }
        function Find-SidebarElement {
            param($Property, $Value, [switch] $Optional)
            $scanning = [SidebarReviewKeyboard]::Taps -gt 0 -and -not $state.Finished
            switch ($Value) {
                ScanNetworkMenuButton { $picker.Current.IsEnabled = -not $scanning; return $picker }
                ScanButton { if (-not $scanning) { return $scan }; return $null }
                CancelButton { if ($scanning) { return $cancelControl }; return $null }
                ScanProgressBar { return [pscustomobject]@{} }
            }
            $state.ContextChecks++
            Find-UiRegressionElement -Container { 'review window' } -Condition "$Property/$Value" `
                -Description "visible scan context '$Value'" -Optional:$Optional -Find {
                    param($Owner, $Match)
                    if ($Match -eq 'AutomationId/NetworkPage') {
                        if ($case -ne 'missing' -or -not $state.Finished) { return $page }
                    }
                    elseif ($Match -eq 'Name/Public IP address') { return $heading }
                }
        }
        $arguments = if ($case -eq 'name') {
            @{ Sentinel = 'Public IP address' }
        } else {
            @{ Sentinel = 'NetworkPage'; SentinelProperty = 'AutomationId'; Cancel = $case -eq 'cancelled' }
        }
        try {
            if ($case -in @('hidden', 'missing')) {
                Assert-RegressionFailure { Test-SharedScanContext @arguments } "*visible scan context 'NetworkPage'*"
            }
            else {
                Test-SharedScanContext @arguments
            }
            Assert-Regression ($state.Finished -and $state.ContextChecks -eq 3) 'Scan context must be checked before, during and after scanning.'
            Assert-Regression ([SidebarReviewKeyboard]::Taps -eq $(if ($case -eq 'cancelled') { 2 } else { 1 })) 'Context checks must preserve keyboard scan/cancel entry.'
            Assert-Regression (-not (Test-Path -LiteralPath $scanHoldPath)) 'Context failures must still release the isolated scan hold.'
            if ($case -in @('completed', 'cancelled')) {
                Assert-Regression ($heading.Current.IsOffscreen -and -not $page.Current.IsOffscreen) 'The retained Network viewport must remain valid when its heading scrolls offscreen.'
            }
        }
        finally {
            if (Test-Path -LiteralPath $scanHoldPath) { Remove-Item -LiteralPath $scanHoldPath }
        }
    }
}
foreach ($initialWidth in @(480, 640)) {
    & {
        . (Join-Path $PSScriptRoot 'UiRegression\Sidebar.Scans.Helpers.ps1')
        $expandedWidth = 1280
        $state = @{ Width = $initialWidth; OverviewSelected = $false; BaselineMeasured = $false }
        function Set-SidebarWindowWidth([int] $LogicalWidth) { $state.Width = $LogicalWidth }
        function Select-SidebarPage([string] $Name, [string] $Sentinel) {
            Assert-Regression ($state.Width -eq $expandedWidth) 'Text-scale setup must make navigation reachable before selecting Overview.'
            Assert-Regression ($Name -eq 'Overview' -and $Sentinel -eq 'Public IP') 'Text-scale setup must retain its Overview context.'
            $state.OverviewSelected = $true
        }
        function Find-SidebarElement($Property, $Value) {
            Assert-Regression ($state.OverviewSelected -and $state.Width -eq $expandedWidth) 'The unscaled scan baseline must measure the full label at expanded width.'
            Assert-Regression ($Property -eq 'AutomationId' -and $Value -eq 'ScanButton') 'Text-scale setup must measure the shared scan action.'
            $state.BaselineMeasured = $true
            throw 'Text-scale baseline reached without desktop automation.'
        }
        $previousActions = $env:GITHUB_ACTIONS
        try {
            $env:GITHUB_ACTIONS = 'true'
            Assert-RegressionFailure { Test-ScanTextScaling } 'Text-scale baseline reached without desktop automation.'
            Assert-Regression $state.BaselineMeasured 'Text-scale setup did not reach its expanded baseline.'
        }
        finally { $env:GITHUB_ACTIONS = $previousActions }
    }
}
foreach ($case in @('scaled', 'unscaled', 'wrapped', 'clipped', 'missing', 'disabled', 'outside')) {
    & {
        . (Join-Path $PSScriptRoot 'UiRegression\Sidebar.Scans.Helpers.ps1')
        $root = [pscustomobject]@{ Current = @{ BoundingRectangle = [System.Windows.Rect]::new(0, 0, 640, 720) } }
        $text = [pscustomobject]@{ Current = @{
            Name = 'Scan LAN'; IsOffscreen = $false
            BoundingRectangle = [System.Windows.Rect]::new(100, 105,
                $(if ($case -in @('unscaled', 'wrapped')) { 55 } else { 106 }),
                $(if ($case -eq 'unscaled') { 19 } else { 34 }))
        } }
        $scan = [pscustomobject]@{ Current = @{
            Name = 'Scan LAN'; IsEnabled = $case -ne 'disabled'
            BoundingRectangle = [System.Windows.Rect]::new(80, 100, 240, 47)
        } }
        if ($case -eq 'clipped') { $text.Current.BoundingRectangle = [System.Windows.Rect]::new(300, 105, 110, 37) }
        if ($case -eq 'outside') { $root.Current.BoundingRectangle = [System.Windows.Rect]::new(0, 0, 100, 720) }
        $scan | Add-Member ScriptMethod FindFirst {
            param($Scope, $Condition)
            Assert-Regression ($Condition.Value -eq [System.Windows.Automation.ControlType]::Text.Id) 'Scale checks must measure the actual text peer, not button padding.'
            if ($case -ne 'missing') { return $text }
        }
        function Find-SidebarElement($Property, $Value) { return $scan }
        function Save-SidebarAppearance($Name) { $state.Captured = $true }
        $state = @{ Captured = $false }
        if ($case -eq 'scaled') {
            Assert-ScaledScanAction -NormalTextBounds ([System.Windows.Rect]::new(0, 0, 55, 19)) -Width 1280
            Assert-Regression (-not $state.Captured) 'Correctly scaled text must not produce failure evidence.'
        }
        else {
            Assert-RegressionFailure { Assert-ScaledScanAction -NormalTextBounds ([System.Windows.Rect]::new(0, 0, 55, 19)) -Width 1280 } '*label must grow without clipping*'
            Assert-Regression $state.Captured 'Scale failures must capture evidence before settings restoration.'
        }
    }
}
foreach ($case in @('compact', 'name', 'help', 'clipped', 'visible-label')) {
    & {
        . (Join-Path $PSScriptRoot 'UiRegression\Sidebar.Scans.Helpers.ps1')
        $root = [pscustomobject]@{ Current = [pscustomobject]@{ BoundingRectangle = [Windows.Rect]::new(0, 0, 480, 720) } }
        $scan = [pscustomobject]@{ Current = [pscustomobject]@{
            Name = $(if ($case -eq 'name') { '' } else { 'Scan LAN' })
            HelpText = $(if ($case -eq 'help') { '' } else { 'Ready for your first scan' })
            IsEnabled = $true
            BoundingRectangle = $(if ($case -eq 'clipped') { [Windows.Rect]::new(470, 4, 40, 32) } else { [Windows.Rect]::new(200, 4, 40, 32) })
        } }
        $text = [pscustomobject]@{ Current = [pscustomobject]@{
            IsOffscreen = $case -ne 'visible-label'
            BoundingRectangle = [Windows.Rect]::new(210, 8, 20, 20)
        } }
        $scan | Add-Member ScriptMethod FindFirst { param($Scope, $Condition) return $text }
        function Find-SidebarElement($Property, $Value) { return $scan }
        if ($case -eq 'compact') {
            Assert-ScaledScanAction -NormalTextBounds ([Windows.Rect]::new(0, 0, 55, 19)) -Width 480
        }
        else {
            Assert-RegressionFailure {
                Assert-ScaledScanAction -NormalTextBounds ([Windows.Rect]::new(0, 0, 55, 19)) -Width 480
            } '*compact scaled title-bar action*'
        }
    }
}
foreach ($iconCase in @('collapsed', 'expanded', 'oversized', 'undersized')) {
    & {
        . (Join-Path $PSScriptRoot 'UiRegression\Sidebar.Navigation.Helpers.ps1')
        $ScreenshotDirectory = Join-Path ([IO.Path]::GetTempPath()) "fingvibe-sidebar-icons-$([Guid]::NewGuid().ToString('N'))"
        $null = New-Item -ItemType Directory -Path $ScreenshotDirectory
        $scale = 1
        $windowHandle = [IntPtr]::Zero
        $ids = @('OverviewNavItem', 'NetworkNavItem', 'DevicesNavItem', 'PeopleRoomsNavItem', 'ToolsNavItem')
        function Get-UiReviewWindowBounds($Handle) { return [Windows.Rect]::new(0, 0, 240, 520) }
        function Find-SidebarElement($Property, $Value) {
            $index = [Array]::IndexOf($ids, $Value)
            $height = if ($iconCase -eq 'collapsed') { 40 } else { 76 }
            [pscustomobject]@{ Current = @{ BoundingRectangle = [Windows.Rect]::new(0, (20 + 100 * $index), 216, $height) } }
        }
        $bitmap = [Drawing.Bitmap]::new(240, 520)
        $graphics = [Drawing.Graphics]::FromImage($bitmap)
        try {
            $graphics.Clear([Drawing.Color]::White)
            $size = switch ($iconCase) { oversized { 26 }; undersized { 16 }; default { 21 } }
            foreach ($index in 0..4) {
                $top = 20 + 100 * $index
                $graphics.DrawRectangle([Drawing.Pens]::Black, 1, $top, 213, 39)
                $graphics.FillRectangle([Drawing.Brushes]::Black, 14, ($top + 8), $size, $size)
                if ($iconCase -ne 'collapsed') {
                    $graphics.DrawString('Room map', [Drawing.SystemFonts]::DefaultFont, [Drawing.Brushes]::Black, 54, ($top + 48))
                }
            }
            $bitmap.Save((Join-Path $ScreenshotDirectory 'icons.png'))
            if ($iconCase -in @('collapsed', 'expanded')) { Assert-SidebarFamilyIcons icons }
            else { Assert-RegressionFailure { Assert-SidebarFamilyIcons icons } '*family icon must render at 24 DIPs*' }
        }
        finally {
            $graphics.Dispose()
            $bitmap.Dispose()
            Remove-Item -LiteralPath $ScreenshotDirectory -Recurse -Force
        }
    }
}
& {
    $controlsAst = [Management.Automation.Language.Parser]::ParseFile(
        (Join-Path $PSScriptRoot 'UiRegression\Sidebar.Controls.Helpers.ps1'), [ref]$null, [ref]$null)
    $selectPage = $controlsAst.Find({
        param($node)
        $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq 'Select-SidebarPage'
    }, $true)
    Invoke-Expression $selectPage.Extent.Text
    $selection = [pscustomobject]@{ Current = @{ IsSelected = $false } }
    $selection | Add-Member ScriptMethod Select { $this.Current.IsSelected = $true }
    $navigation = [pscustomobject]@{ Current = @{ IsOffscreen = $false } }
    $navigation | Add-Member ScriptMethod GetCurrentPattern { param($Pattern) return $selection }
    function Find-UiRegressionElement { param($Container, $Condition, $Description) return $navigation }
    $lookups = [Collections.Generic.List[string]]::new()
    function Find-SidebarElement { param($Property, $Value) $lookups.Add("$Property/$Value") }
    Select-SidebarPage Tools ToolsLanding AutomationId
    Select-SidebarPage Devices 'Search devices'
    Assert-Regression ($selection.Current.IsSelected -and
        $lookups[0] -eq 'AutomationId/ToolsLanding' -and $lookups[1] -eq 'Name/Search devices') `
        'Tools readiness must use its viewport even when every card is offscreen, preserving name-based sentinels elsewhere.'
    $peerState = @{ Lookups = 0; Selects = 0; Failure = 'bounds' }
    $selection | Add-Member ScriptMethod Select {
        $peerState.Selects++
        switch ($peerState.Failure) {
            bounds {
                if ($peerState.Selects -eq 1) {
                    throw [Runtime.InteropServices.COMException]::new('Invalidated item index.', -2147483637)
                }
            }
            unavailable { throw [System.Windows.Automation.ElementNotAvailableException]::new() }
            unexpected { throw 'Unexpected selection failure.' }
        }
        $this.Current.IsSelected = $true
    } -Force
    function Find-UiRegressionElement {
        param($Container, $Condition, $Description)
        Assert-Regression ($Condition -is [System.Windows.Automation.Condition]) `
            'The navigation lookup must retain its UIA condition across nested wait scopes.'
        $peerState.Lookups++
        return $navigation
    }
    function Wait-UiRegressionState {
        param([scriptblock] $Condition, [string] $Description)
        foreach ($attempt in 1..3) { if (& $Condition) { return } }
        throw "Timed out waiting for $Description."
    }
    Select-SidebarPage Tools ToolsLanding AutomationId
    Assert-Regression ($peerState.Lookups -eq 2 -and $peerState.Selects -eq 2) `
        'An invalidated navigation index must reacquire its peer rather than reusing the failed provider.'
    $peerState.Failure = 'unavailable'
    Assert-RegressionFailure { Select-SidebarPage Tools ToolsLanding AutomationId } '*Timed out*selected navigation*'
    $peerState.Failure = 'unexpected'
    Assert-RegressionFailure { Select-SidebarPage Tools ToolsLanding AutomationId } '*Unexpected selection failure*'
}
& {
    $responsiveAst = [Management.Automation.Language.Parser]::ParseFile(
        (Join-Path $PSScriptRoot 'UiRegression\Sidebar.Responsive.Scenario.ps1'), [ref]$null, [ref]$null)
    $networkLoop = $responsiveAst.Find({
        param($node)
        $node -is [Management.Automation.Language.ForEachStatementAst] -and $node.Variable.VariablePath.UserPath -eq 'entry'
    }, $true)
    $state = @{ Foreground = $false; Focus = ''; Open = $false; Children = 0 }
    $network = [pscustomobject]@{ Current = @{ HasKeyboardFocus = $false } }
    $network | Add-Member ScriptMethod SetFocus {
        Assert-Regression $state.Foreground 'Compact navigation must own foreground before sending input.'
        $state.Focus = 'Network'
        $this.Current.HasKeyboardFocus = $true
    }
    $network | Add-Member ScriptMethod GetCurrentPattern {
        param($Pattern)
        throw 'Property selection/expansion does not invoke the compact NavigationView flyout.'
    }
    $child = [pscustomobject]@{}
    $child | Add-Member ScriptMethod SetFocus { $state.Focus = 'Child' }
    $back = [pscustomobject]@{}
    $back | Add-Member ScriptMethod Invoke { $state.Open = $false }
    $back | Add-Member ScriptMethod GetCurrentPattern { param($Pattern) return $this }
    function Focus-SidebarWindow { $state.Foreground = $true }
    function Invoke-TestNetworkEnter {
        if ($state.Focus -eq 'Network') { $state.Open = $true }
        else { $state.Children++ }
    }
    function Find-SidebarElement($Property, $Value) {
        if ($Value -eq 'NetworkNavItem') { return $network }
        if ($Value -in @('NetworkActivityNavItem', 'NetworkHealthToolNavItem')) {
            Assert-Regression $state.Open 'Compact Network children must be reached through the actual native flyout.'
            return $child
        }
        if ($Value -eq 'Back to Network') { return $back }
        return $true
    }
    Invoke-Expression ($networkLoop.Extent.Text.Replace('[SidebarReviewKeyboard]::Tap(0x0D)', 'Invoke-TestNetworkEnter'))
    Assert-Regression ($state.Children -eq 2) 'Both compact Network children must still be keyboard-activated.'
}
foreach ($leakingDivider in @($false, $true)) {
    & {
        $responsiveAst = [Management.Automation.Language.Parser]::ParseFile(
            (Join-Path $PSScriptRoot 'UiRegression\Sidebar.Responsive.Scenario.ps1'), [ref]$null, [ref]$null)
        $overlayLoop = $responsiveAst.Find({
            param($node)
            $node -is [Management.Automation.Language.ForEachStatementAst] -and $node.Variable.VariablePath.UserPath -eq 'width'
        }, $true)
        $state = @{ Open = $false; Closed = 0 }
        function Set-SidebarWindowWidth($Width) { $state.Open = $false }
        function Test-TitleBarLayout {}
        function Resize-SidebarPane($Widths) {}
        function Assert-SidebarPaneWidth($Expected) {}
        function Save-SidebarAppearance { param($Name, [switch] $AssertMatchingSolid) }
        function Select-SidebarPage($Name, $Sentinel) {
            Assert-Regression $state.Open 'Selecting a parent must leave its native overlay open for subtabs.'
        }
        function Switch-SidebarPane {
            $state.Open = -not $state.Open
            if (-not $state.Open) { $state.Closed++ }
        }
        function Find-SidebarElement {
            param($Property, $Value, [switch] $Optional)
            if ($Value -eq 'NavigationPaneHeading') { return $state.Open }
            if ($Value -eq 'NavigationResizeGrip') { return $state.Open -or $leakingDivider }
            return $true
        }
        if ($leakingDivider) {
            Assert-RegressionFailure { Invoke-Expression $overlayLoop.Extent.Text } '*closed minimal-mode pane*resize divider*'
        }
        else { Invoke-Expression $overlayLoop.Extent.Text }
        Assert-Regression ($state.Closed -eq 1) 'The minimal overlay must actually close before checking the resize divider.'
    }
}
foreach ($focusable in @($true, $false)) {
foreach ($ownerId in @('PersonDetailPage', 'ToolsLanding')) {
    & {
        $state = @{ PageLookups = 0; FocusCalls = 0; PositionCalls = 0 }
        $target = [pscustomobject]@{ Current = [pscustomobject]@{
            IsKeyboardFocusable = $focusable; IsOffscreen = $false
            BoundingRectangle = [pscustomobject]@{ IsEmpty = $false; Width = 100; Height = 30 }
        } }
        $target | Add-Member ScriptMethod SetFocus { $state.FocusCalls++ }
        $target | Add-Member ScriptMethod TryGetCurrentPattern { param($Pattern, $Output) return $false }
        $page = [pscustomobject]@{}
        $page | Add-Member ScriptMethod FindFirst {
            param($Scope, [System.Windows.Automation.Condition] $Match)
            Assert-Regression ($Match.Value -eq 'EditPersonDetailButton') 'Person lookup lost its target condition inside a wait.'
            return $target
        }
        $page | Add-Member ScriptMethod FindAll {
            param($Scope, [System.Windows.Automation.Condition] $Match)
            Assert-Regression ($Match.Value -eq 'EditPersonDetailButton') 'Visible lookup must retain the same Person target.'
            return @($target)
        }
        $root = [pscustomobject]@{}
        $root | Add-Member ScriptMethod FindFirst {
            param($Scope, [System.Windows.Automation.Condition] $Match)
            Assert-Regression ($Match.Value -eq $ownerId) 'Positioned lookup must remain scoped to its owning viewport.'
            $state.PageLookups++
            if ($state.PageLookups -gt 1) { return $page }
        }
        function Show-UiRegressionScrollTargets {
            param($Description, $GetViewport, $GetTargets, $GetWindow)
            $state.PositionCalls++
            Wait-UiRegressionState -Description $Description -Condition { & $GetTargets }
        }
        $found = Find-PeopleRoomsElement AutomationId EditPersonDetailButton $ownerId
        Assert-Regression ($found -eq $target -and $state.PageLookups -ge 3) 'Person lookup must await and reacquire its page.'
        Assert-Regression ($state.FocusCalls -eq [int]$focusable) 'Focusable Person controls must retain focus-based positioning.'
        Assert-Regression ($state.PositionCalls -eq [int](-not $focusable)) 'Nonfocusable Person controls must retain viewport positioning.'
    }
}
}
& {
    $state = @{ Observations = 0; Invocations = 0 }
    $dialog = [pscustomobject]@{ Current = [pscustomobject]@{
        IsOffscreen = $false
        BoundingRectangle = [pscustomobject]@{ IsEmpty = $false; Width = 100; Height = 100 }
    } }
    $root = [pscustomobject]@{}
    $root | Add-Member ScriptMethod FindFirst {
        param($Scope, $Match)
        $state.Observations++
        if ($state.Observations -lt 3) { return $dialog }
        return $null
    }
    $invoke = [pscustomobject]@{}
    $invoke | Add-Member ScriptMethod Invoke { $state.Invocations++ }
    $button = [pscustomobject]@{}
    $button | Add-Member ScriptMethod GetCurrentPattern { param($Pattern) return $invoke }
    function Find-PeopleRoomsElement {
        param($Property, $Value, $OwnerId)
        Assert-Regression ($OwnerId -eq 'PeopleRoomsDialog') 'Dialog actions must not fall back to a same-named button on the underlying detail page.'
        return $button
    }
    foreach ($action in @('Cancel', 'Delete')) {
        $state.Observations = 0
        Invoke-PeopleRoomsElement Name $action
        Assert-Regression ($state.Observations -eq 3) "$action must await actual dialog dismissal before another dialog or page lookup."
    }
    $state.Observations = 0
    Invoke-PeopleRoomsElement Name Save
    Assert-Regression ($state.Observations -eq 0 -and $state.Invocations -eq 3) 'Save must allow validation and persistence errors to retain their dialog.'
}
