Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

public static class AppearanceReviewPicker
{
    [DllImport("user32.dll")]
    private static extern IntPtr GetDlgItem(IntPtr dialog, int id);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr window, StringBuilder name, int capacity);
    [DllImport("user32.dll")]
    private static extern int GetDlgCtrlID(IntPtr window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, UIntPtr parameter,
        string text, uint flags, uint timeout, out UIntPtr result);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, UIntPtr parameter,
        IntPtr value, uint flags, uint timeout, out UIntPtr result);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostMessage(IntPtr window, uint message, IntPtr parameter, IntPtr value);

    private static IntPtr FindEdit(IntPtr parent, bool fileNameOnly = false)
    {
        if (parent == IntPtr.Zero) return IntPtr.Zero;
        var name = new StringBuilder(256);
        GetClassName(parent, name, name.Capacity);
        if (name.ToString() == "Edit" && (!fileNameOnly || GetDlgCtrlID(parent) == 1001)) return parent;
        var child = IntPtr.Zero;
        while ((child = FindWindowEx(parent, child, null, null)) != IntPtr.Zero)
        {
            var edit = FindEdit(child, fileNameOnly);
            if (edit != IntPtr.Zero) return edit;
        }
        return IntPtr.Zero;
    }

    private static IntPtr FindFileName(IntPtr dialog)
    {
        var edit = FindEdit(GetDlgItem(dialog, 1148));
        return edit != IntPtr.Zero ? edit : FindEdit(dialog, true);
    }

    public static bool IsReady(IntPtr dialog)
    {
        return FindFileName(dialog) != IntPtr.Zero &&
            GetDlgItem(dialog, 1) != IntPtr.Zero && GetDlgItem(dialog, 2) != IntPtr.Zero;
    }

    public static void Choose(IntPtr dialog, string path)
    {
        if (!string.IsNullOrEmpty(path))
        {
            var filename = FindFileName(dialog);
            if (filename == IntPtr.Zero)
                throw new InvalidOperationException("The native picker has no file-name control.");
            UIntPtr result;
            // WM_SETTEXT alone does not update the shell's pending filename on the hosted desktop.
            if (SendMessageTimeout(dialog, 0x0028, new UIntPtr(unchecked((ulong)filename.ToInt64())),
                    new IntPtr(1), 2, 5000, out result) == IntPtr.Zero ||
                SendMessageTimeout(filename, 0x00b1, UIntPtr.Zero, new IntPtr(-1),
                    2, 5000, out result) == IntPtr.Zero ||
                SendMessageTimeout(filename, 0x00c2, new UIntPtr(1), path,
                    2, 5000, out result) == IntPtr.Zero)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Editing the picker file name failed.");
        }
        var button = GetDlgItem(dialog, string.IsNullOrEmpty(path) ? 2 : 1);
        if (button == IntPtr.Zero)
            throw new InvalidOperationException("The native picker has no Open/Cancel control.");
        if (!PostMessage(button, 0x00f5, IntPtr.Zero, IntPtr.Zero))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Activating the picker action failed.");
    }

}
'@

function Get-AppearanceSurfaceSamples([string] $Name) {
    Save-SidebarAppearance $Name
    $window = Get-UiReviewWindowBounds $windowHandle
    $title = (Find-SidebarElement AutomationId TitleBarMinimizeButton).Current.BoundingRectangle
    $bitmap = [Drawing.Bitmap]::new((Join-Path $ScreenshotDirectory "$Name.png"))
    try {
        return @{
            Title = $bitmap.GetPixel([int](280 * $scale), [int]($title.Bottom - $window.Top - 2 * $scale))
            Sidebar = $bitmap.GetPixel([int](16 * $scale), [int]($window.Height - 160 * $scale))
            Content = $bitmap.GetPixel([int]($window.Width - 48 * $scale), [int]($window.Height - 64 * $scale))
        }
    }
    finally { $bitmap.Dispose() }
}

function Assert-HeaderArtworkInTitleBar([string] $Baseline, [string] $Name, [switch] $Hidden, [switch] $CustomImage) {
    Save-SidebarAppearance $Name
    $window = Get-UiReviewWindowBounds $windowHandle
    $identity = (Find-SidebarElement AutomationId AppIdentityTagline).Current.BoundingRectangle
    $title = (Find-SidebarElement AutomationId TitleBarMinimizeButton).Current.BoundingRectangle
    $scan = (Find-SidebarElement AutomationId ScanButton).Current.BoundingRectangle
    $left = [int]($identity.Right - $window.Left + 40 * $scale)
    $right = [int]($scan.Left - $window.Left - 40 * $scale)
    if ($right - $left -lt 80 * $scale) { throw 'Header artwork check needs an expanded window.' }
    $before = [Drawing.Bitmap]::new((Join-Path $ScreenshotDirectory "$Baseline.png"))
    $after = [Drawing.Bitmap]::new((Join-Path $ScreenshotDirectory "$Name.png"))
    try {
        $changed = 0
        for ($y = [int](6 * $scale); $y -lt $title.Bottom - $window.Top - 6 * $scale; $y += 2) {
            for ($x = $left; $x -lt $right; $x += 2) {
                $a = $before.GetPixel($x, $y)
                $b = $after.GetPixel($x, $y)
                if ([Math]::Abs($a.R - $b.R) + [Math]::Abs($a.G - $b.G) + [Math]::Abs($a.B - $b.B) -gt 12) {
                    $changed++
                }
            }
        }
        if ($Hidden) {
            if ($changed -ne 0) { throw "$Name must hide header artwork." }
        }
        elseif ($changed -lt 20) { throw "$Name must visibly render artwork inside the title bar, not just below it." }
        if ($CustomImage) {
            $x = [int]($right - 20 * $scale)
            $difference = {
                param([int] $Y)
                $a = $before.GetPixel($x, $Y)
                $b = $after.GetPixel($x, $Y)
                [Math]::Abs($a.R - $b.R) + [Math]::Abs($a.G - $b.G) + [Math]::Abs($a.B - $b.B)
            }
            $edge = & $difference ([int](2 * $scale))
            $fade = & $difference ([int](8 * $scale))
            $full = & $difference ([int](14 * $scale))
            if ($edge -gt 3 -or $fade -lt 4 -or $full -le $fade + 4) {
                throw "$Name must leave a top gap and fade into the title-bar artwork: edge=$edge, fade=$fade, full=$full."
            }
            $body = & $difference ([int]($title.Bottom - $window.Top + 120 * $scale))
            if ($body -lt 8) {
                throw "$Name must still show through the main surface near its original lower extent."
            }
        }
    }
    finally { $before.Dispose(); $after.Dispose() }
}

function Test-HeaderDecorations {
    foreach ($mode in @('Light', 'Dark')) {
        Set-SidebarAppearance ThemePicker "Standard $mode"
        Set-SidebarAppearance HeaderImagePicker None
        foreach ($color in @('Blue', 'Rose')) {
            Select-SidebarPage Settings 'Window backdrop'
            Set-UiReviewAppearanceChoice -Root $root -Picker ThemePicker -Choice $color
            Select-SidebarPage 'People & rooms' 'Search people and rooms'
            $name = "header-wedges-$mode-$color"
            Save-SidebarAppearance $name
            $window = Get-UiReviewWindowBounds $windowHandle
            $title = (Find-SidebarElement AutomationId TitleBarMinimizeButton).Current.BoundingRectangle
            $bitmap = [Drawing.Bitmap]::new((Join-Path $ScreenshotDirectory "$name.png"))
            try {
                $y = [int]($title.Bottom - $window.Top + 4 * $scale)
                $inside = $bitmap.GetPixel([int](16 * $scale), $y)
                $gap = $bitmap.GetPixel([int](68 * $scale), $y)
                $redChange = [int]$inside.R - $gap.R
                $blueChange = [int]$inside.B - $gap.B
                if (($color -eq 'Blue' -and $blueChange - $redChange -lt 2) -or
                    ($color -eq 'Rose' -and $redChange - $blueChange -lt 2)) {
                    throw "$name must tint the downward wedge, leaving the gap uncolored even with header image None."
                }
            }
            finally { $bitmap.Dispose() }
        }
        $baseline = "header-wedges-$mode-Rose"
        Set-SidebarAppearance HeaderImagePicker 'Network architecture'
        Assert-HeaderArtworkInTitleBar $baseline "header-artwork-$mode"
        try {
            Set-SidebarWindowWidth 980
            Set-SidebarAppearance HeaderImagePicker None
            Save-SidebarAppearance "header-narrow-none-$mode"
            Set-SidebarAppearance HeaderImagePicker 'Network architecture'
            Assert-HeaderArtworkInTitleBar "header-narrow-none-$mode" "header-narrow-$mode" -Hidden
        }
        finally { Set-SidebarWindowWidth $expandedWidth }
    }
    $highContrast = [SidebarReviewKeyboard]::GetHighContrastFlags()
    try {
        [SidebarReviewKeyboard]::SetHighContrastFlags($highContrast -bor 1)
        Start-Sleep -Seconds 2
        Set-SidebarAppearance HeaderImagePicker None
        Save-SidebarAppearance 'header-high-contrast-none'
        $bitmap = [Drawing.Bitmap]::new((Join-Path $ScreenshotDirectory 'header-high-contrast-none.png'))
        try {
            $window = Get-UiReviewWindowBounds $windowHandle
            $title = (Find-SidebarElement AutomationId TitleBarMinimizeButton).Current.BoundingRectangle
            $y = [int]($title.Bottom - $window.Top + 4 * $scale)
            if ($bitmap.GetPixel([int](16 * $scale), $y).ToArgb() -ne
                $bitmap.GetPixel([int](68 * $scale), $y).ToArgb()) {
                throw 'High contrast must hide the accent wedges.'
            }
        }
        finally { $bitmap.Dispose() }
        Set-SidebarAppearance HeaderImagePicker 'Network architecture'
        Assert-HeaderArtworkInTitleBar 'header-high-contrast-none' 'header-high-contrast' -Hidden
    }
    finally {
        [SidebarReviewKeyboard]::SetHighContrastFlags($highContrast)
        Start-Sleep -Seconds 2
    }
    Set-SidebarAppearance ThemePicker 'Standard Light'
    Set-SidebarAppearance HeaderImagePicker None
}

function Test-AppearanceSurfaceTint {
    Set-SidebarAppearance ThemePicker 'Standard Light'
    foreach ($material in @('None', 'Mica', 'Mica Alt', 'Acrylic', 'Thin Acrylic')) {
        Set-SidebarAppearance BackdropPicker $material
        $samples = @{}
        foreach ($color in @('Blue', 'Rose')) {
            Select-SidebarPage Settings 'Window backdrop'
            Set-UiReviewAppearanceChoice -Root $root -Picker ThemePicker -Choice $color
            Select-SidebarPage 'People & rooms' 'Search people and rooms'
            $samples[$color] = Get-AppearanceSurfaceSamples "tint-$($material -replace ' ', '-')-$color"
        }
        foreach ($surface in @('Title', 'Sidebar', 'Content')) {
            $blue = $samples.Blue[$surface]
            $rose = $samples.Rose[$surface]
            if ($rose.R - $blue.R -lt 2 -or $blue.B - $rose.B -lt 1) {
                throw "$material must apply the selected palette to $surface, not just the content cards: Blue=$blue; Rose=$rose."
            }
        }
    }
    Set-SidebarAppearance BackdropPicker None
    Save-SidebarAppearance 'coordinated-solid-rose' -AssertMatchingSolid
}

function Select-AppearanceTile([string] $Gallery, [string] $Name) {
    Show-SettingsSection $Gallery
    $galleryElement = Find-SidebarElement AutomationId $Gallery
    $item = $galleryElement.FindFirst([System.Windows.Automation.TreeScope]::Children,
        [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::NameProperty, $Name))
    if (-not $item) { throw "Missing $Gallery tile '$Name'." }
    $item.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Focus-SidebarWindow
    $item.SetFocus()
    $null = Wait-UiRegressionState -Description "$Gallery keyboard focus" -Condition { $item.Current.HasKeyboardFocus }
    return $item
}

function Select-AppearancePickerPath($Dialog, [string] $Path) {
    $handle = [IntPtr]$Dialog.Current.NativeWindowHandle
    if ($Path) {
        # CI capture directories are checkout-relative, not relative to the picker's current folder.
        $Path = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
        $folder = [IO.Path]::GetDirectoryName($Path)
        [AppearanceReviewPicker]::Choose($handle, "$folder\")
        $null = Wait-UiRegressionState -Description 'native picker fixture folder' -Condition {
            # The filename edit and address toolbar both expose automation ID 1001.
            $address = $Dialog.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
                [System.Windows.Automation.AndCondition]::new(
                    [System.Windows.Automation.PropertyCondition]::new(
                        [System.Windows.Automation.AutomationElement]::AutomationIdProperty, '1001'),
                    [System.Windows.Automation.PropertyCondition]::new(
                        [System.Windows.Automation.AutomationElement]::ClassNameProperty, 'ToolbarWindow32')))
            $address -and $address.Current.Name -eq "Address: $folder"
        }
        [AppearanceReviewPicker]::Choose($handle, [IO.Path]::GetFileName($Path))
    }
    else { [AppearanceReviewPicker]::Choose($handle, $null) }
}

function Invoke-AppearanceImageBrowse([string] $Path) {
    if ($Path -and -not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        throw "Header image fixture does not exist: '$Path'."
    }
    Show-SettingsSection BrowseHeaderImageButton
    (Find-SidebarElement AutomationId BrowseHeaderImageButton).GetCurrentPattern(
        [System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    # FileOpenPicker is a separate native dialog, not a descendant of the XAML window.
    $dialog = Wait-UiRegressionState -Description 'header image file picker' -Condition {
        $handle = [UiReviewNativeWindow]::GetForegroundWindow()
        if ($handle -eq $windowHandle -or $handle -eq [IntPtr]::Zero) { return }
        $candidate = [System.Windows.Automation.AutomationElement]::FromHandle($handle)
        if ($candidate.Current.ClassName -eq '#32770') { return $candidate }
    }
    # Classic picker controls have no UIA patterns on the runner; bound text input and post the real button click.
    Write-Host "Native header picker action: '$Path'."
    Select-AppearancePickerPath $dialog $Path
    $null = Wait-UiRegressionState -Description 'header image picker closed' -Condition {
        [UiReviewNativeWindow]::GetForegroundWindow() -eq $windowHandle
    }
}

function Test-AppearanceAssets {
    if ($env:GITHUB_ACTIONS -ne 'true') { throw 'Appearance asset checks require a disposable GitHub Actions desktop.' }
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    try {
        $principal = [Security.Principal.WindowsPrincipal]::new($identity)
        Write-Host "Appearance review elevated: $($principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator))."
    }
    finally { $identity.Dispose() }
    $savedAppearance = $env:FINGVIBE_UI_REVIEW_APPEARANCE
    $directory = Join-Path $fixtureDirectory 'appearance-assets'
    $null = New-Item -ItemType Directory -Path $directory
    $appearancePath = Join-Path $directory 'appearance.json'
    $customPath = Join-Path $directory 'appearance-header.image'
    $initial = @{ theme = 'StandardLight'; backdrop = 'Solid'; colorPreset = 'default'; headerImage = 'none'; font = 'Default' }
    $initial | ConvertTo-Json | Set-Content -LiteralPath $appearancePath
    Stop-SidebarApp
    try {
        $env:FINGVIBE_UI_REVIEW_APPEARANCE = $appearancePath
        Start-SidebarApp
        Set-SidebarWindowWidth $expandedWidth
        Test-AppearanceSurfaceTint
        Test-HeaderDecorations
        Select-SidebarPage Settings 'Window backdrop'
        $tile = Select-AppearanceTile ColorGallery Default
        [SidebarReviewKeyboard]::Tap(0x27)
        $null = Wait-UiRegressionState -Description 'keyboard focus on next color tile' -Condition {
            [System.Windows.Automation.AutomationElement]::FocusedElement.Current.Name -eq 'Plain white'
        }
        [SidebarReviewKeyboard]::Tap(0x20)
        $null = Wait-UiRegressionState -Description 'keyboard color gallery selection saved' -Condition {
            (Get-Content -LiteralPath $appearancePath -Raw | ConvertFrom-Json).colorPreset -eq 'plain'
        }
        $before = Get-Content -LiteralPath $appearancePath -Raw
        Show-SettingsSection EditCustomColorButton
        $edit = Find-SidebarElement AutomationId EditCustomColorButton
        Focus-SidebarWindow
        $edit.SetFocus()
        $null = Wait-UiRegressionState -Description 'custom color edit button keyboard focus' -Condition {
            $edit.Current.HasKeyboardFocus
        }
        [SidebarReviewKeyboard]::Tap(0x20)
        $null = Wait-UiRegressionState -Description 'corner color button opens the picker' -Condition {
            Find-SidebarElement AutomationId ColorSpectrum -Optional
        }
        [SidebarReviewKeyboard]::Tap(0x1B)
        $null = Wait-UiRegressionState -Description 'custom color flyout dismissed' -Condition {
            -not (Find-SidebarElement AutomationId ColorSpectrum -Optional)
        }
        if ((Get-Content -LiteralPath $appearancePath -Raw) -cne $before) {
            throw 'Opening and cancelling the corner color editor must not select or change the Custom color.'
        }
        $edit.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        $useColor = Wait-UiRegressionState -Description 'custom color apply action' -Condition {
            Find-SidebarElement Name 'Use color' -Optional
        }
        $useColor.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        $null = Wait-UiRegressionState -Description 'edited custom color selected and saved' -Condition {
            (Get-Content -LiteralPath $appearancePath -Raw | ConvertFrom-Json).colorPreset -eq 'custom'
        }
        $null = Select-AppearanceTile ColorGallery Blue
        $null = Select-AppearanceTile ColorGallery Custom
        if ((Get-Content -LiteralPath $appearancePath -Raw | ConvertFrom-Json).colorPreset -ne 'custom' -or
            (Find-SidebarElement AutomationId ColorSpectrum -Optional)) {
            throw 'Selecting the Custom color tile must reuse the color without opening its editor.'
        }
        (Find-SidebarElement AutomationId HeaderImageSection).GetCurrentPattern(
            [System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
        $tile = Select-AppearanceTile HeaderImageGallery 'Network architecture'
        [SidebarReviewKeyboard]::Tap(0x27)
        $null = Wait-UiRegressionState -Description 'keyboard focus on next header tile' -Condition {
            [System.Windows.Automation.AutomationElement]::FocusedElement.Current.Name -eq 'Network nodes'
        }
        [SidebarReviewKeyboard]::Tap(0x20)
        $null = Wait-UiRegressionState -Description 'keyboard header gallery selection saved' -Condition {
            (Get-Content -LiteralPath $appearancePath -Raw | ConvertFrom-Json).headerImage -eq 'nodes'
        }
        $picker = Find-SidebarElement AutomationId HeaderImagePicker
        if ($picker.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()[0].Current.Name -ne 'Network nodes') {
            throw 'The Header image dropdown must reflect gallery selection.'
        }
        foreach ($case in @(
            @{ Name = 'Network architecture'; Id = 'architecture' },
            @{ Name = 'Circuit lines'; Id = 'circuits' },
            @{ Name = 'None'; Id = 'none' }
        )) {
            Set-UiReviewAppearanceChoice -Root $root -Picker HeaderImagePicker -Choice $case.Name
            $gallerySelection = (Find-SidebarElement AutomationId HeaderImageGallery).GetCurrentPattern(
                [System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
            if ($gallerySelection.Count -ne 1 -or $gallerySelection[0].Current.Name -ne $case.Name -or
                (Get-Content -LiteralPath $appearancePath -Raw | ConvertFrom-Json).headerImage -ne $case.Id) {
                throw "Header image dropdown '$($case.Name)' must synchronize the gallery and saved choice."
            }
        }
        foreach ($name in @('Circuit lines', 'None')) { $null = Select-AppearanceTile HeaderImageGallery $name }
        $before = Get-Content -LiteralPath $appearancePath -Raw
        $null = Select-AppearanceTile HeaderImageGallery 'Custom image'
        if ((Get-Content -LiteralPath $appearancePath -Raw) -cne $before) {
            throw 'An empty Custom image tile must not replace the selected header image.'
        }
        Invoke-AppearanceImageBrowse
        if ((Get-Content -LiteralPath $appearancePath -Raw) -cne $before -or (Test-Path -LiteralPath $customPath)) {
            throw 'Cancelling Browse must preserve both the current choice and the custom image.'
        }
        Select-SidebarPage 'People & rooms' 'Search people and rooms'
        Save-SidebarAppearance 'header-custom-none'
        Select-SidebarPage Settings 'Window backdrop'
        foreach ($format in @('Png', 'Jpeg')) {
            $extension = if ($format -eq 'Png') { 'png' } else { 'jpg' }
            $imagePath = Join-Path $directory "import.$extension"
            $bitmap = [Drawing.Bitmap]::new(64, 32)
            $graphics = [Drawing.Graphics]::FromImage($bitmap)
            try {
                $graphics.Clear([Drawing.Color]::Coral)
                $bitmap.Save($imagePath, [Drawing.Imaging.ImageFormat]::$format)
            }
            finally { $graphics.Dispose(); $bitmap.Dispose() }
            Invoke-AppearanceImageBrowse $imagePath
            $null = Wait-UiRegressionState -Description "validated $format header import saved" -Condition {
                (Get-Content -LiteralPath $appearancePath -Raw | ConvertFrom-Json).headerImage -eq 'custom' -and
                    (Test-Path -LiteralPath $customPath) -and
                    (Get-FileHash -LiteralPath $imagePath).Hash -eq (Get-FileHash -LiteralPath $customPath).Hash
            }
            Select-SidebarPage 'People & rooms' 'Search people and rooms'
            Assert-HeaderArtworkInTitleBar 'header-custom-none' "header-custom-$format" -CustomImage
            Select-SidebarPage Settings 'Window backdrop'
            Remove-Item -LiteralPath $imagePath
        }
        $null = Select-AppearanceTile HeaderImageGallery None
        $null = Select-AppearanceTile HeaderImageGallery 'Custom image'
        if ((Get-Content -LiteralPath $appearancePath -Raw | ConvertFrom-Json).headerImage -ne 'custom' -or
            [UiReviewNativeWindow]::GetForegroundWindow() -ne $windowHandle) {
            throw 'Selecting the Custom image tile must reuse the imported image without opening Browse.'
        }
        $before = Get-Content -LiteralPath $appearancePath -Raw
        $hash = (Get-FileHash -LiteralPath $customPath).Hash
        $invalid = Join-Path $directory 'invalid.png'
        Set-Content -LiteralPath $invalid -Value 'Not an image'
        $large = Join-Path $directory 'oversize.png'
        $file = [IO.File]::Create($large)
        try { $file.SetLength(10 * 1024 * 1024 + 1) } finally { $file.Dispose() }
        $huge = Join-Path $directory 'too-many-pixels.png'
        $bitmap = [Drawing.Bitmap]::new(4096, 4096)
        try { $bitmap.Save($huge, [Drawing.Imaging.ImageFormat]::Png) } finally { $bitmap.Dispose() }
        foreach ($case in @(
            @{ Path = $invalid; Message = '*not changed*' },
            @{ Path = $large; Message = '*smaller than 10 MB*' },
            @{ Path = $huge; Message = '*16 megapixels*' }
        )) {
            Invoke-AppearanceImageBrowse $case.Path
            Show-SettingsSection AppearanceAssetStatus
            $null = Wait-UiRegressionState -Description 'invalid image keeps prior choice and reports failure' -Condition {
                (Find-SidebarElement AutomationId AppearanceAssetStatus).Current.Name -like $case.Message
            }
            if ((Get-Content -LiteralPath $appearancePath -Raw) -cne $before -or
                (Get-FileHash -LiteralPath $customPath).Hash -ne $hash) {
                throw 'An invalid image must not replace the saved custom image or appearance choice.'
            }
        }
        foreach ($choice in @('Arial', 'Default (Windows)', 'Arial')) {
            Set-UiReviewAppearanceChoice -Root $root -Picker FontPicker -Choice $choice
            $identity = Find-SidebarElement AutomationId AppIdentityName
            $font = $identity.GetCurrentPattern([System.Windows.Automation.TextPattern]::Pattern).DocumentRange.GetAttributeValue(
                [System.Windows.Automation.TextPattern]::FontNameAttribute)
            if (($choice -eq 'Arial') -ne ($font -eq 'Arial')) {
                throw "Selected font '$choice' must immediately apply to styled headings; got '$font'."
            }
        }
        Stop-SidebarApp
        Start-SidebarApp
        Set-SidebarWindowWidth $expandedWidth
        Select-SidebarPage Settings 'Window backdrop'
        Show-SettingsSection HeaderImageSection
        $headerChoice = (Find-SidebarElement AutomationId HeaderImagePicker).GetCurrentPattern(
            [System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
        if ($headerChoice.Count -ne 1 -or $headerChoice[0].Current.Name -ne 'Custom image') {
            throw 'Custom header image must remain selected after restart, even after moving the original.'
        }
        $identity = Find-SidebarElement AutomationId AppIdentityName
        $font = $identity.GetCurrentPattern([System.Windows.Automation.TextPattern]::Pattern).DocumentRange.GetAttributeValue(
            [System.Windows.Automation.TextPattern]::FontNameAttribute)
        if ($font -ne 'Arial') { throw "Saved text font must render after restart; got '$font'." }
        Remove-Item -LiteralPath $customPath
        Stop-SidebarApp
        Start-SidebarApp
        Set-SidebarWindowWidth $expandedWidth
        Select-SidebarPage Settings 'Window backdrop'
        Show-SettingsSection AppearanceAssetStatus
        if ((Find-SidebarElement AutomationId AppearanceAssetStatus).Current.Name -notlike '*Header image unavailable*') {
            throw 'A missing saved image must explain how to recover.'
        }
        $fontKey = 'SOFTWARE\Microsoft\Windows NT\CurrentVersion\Fonts'
        $installed = @()
        foreach ($hive in @([Microsoft.Win32.Registry]::LocalMachine, [Microsoft.Win32.Registry]::CurrentUser)) {
            $key = $hive.OpenSubKey($fontKey)
            if ($key) {
                try { $installed += $key.GetValueNames() } finally { $key.Dispose() }
            }
        }
        $missingFont = @('Candara', 'Century Gothic', 'Corbel', 'Calibri', 'Bahnschrift') |
            Where-Object {
                $family = $_
                -not @($installed | Where-Object { $_ -eq $family -or $_.StartsWith("$family (") }).Count
            } | Select-Object -First 1
        if ($missingFont) {
            Stop-SidebarApp
            $saved = Get-Content -LiteralPath $appearancePath -Raw | ConvertFrom-Json
            $saved.font = $missingFont
            $saved.headerImage = 'none'
            $saved | ConvertTo-Json | Set-Content -LiteralPath $appearancePath
            Start-SidebarApp
            Set-SidebarWindowWidth $expandedWidth
            Select-SidebarPage Settings 'Window backdrop'
            Show-SettingsSection AppearanceAssetStatus
            if ((Find-SidebarElement AutomationId AppearanceAssetStatus).Current.Name -notlike "*$missingFont*unavailable*") {
                throw 'An unavailable saved font must produce explicit fallback feedback.'
            }
            Show-SettingsSection FontPicker
            $selected = (Find-SidebarElement AutomationId FontPicker).GetCurrentPattern(
                [System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
            if ($selected[0].Current.Name -ne 'Default (Windows)' -or
                (Get-Content -LiteralPath $appearancePath -Raw | ConvertFrom-Json).font -ne $missingFont) {
                throw 'An unavailable font must display Default without overwriting the saved preference.'
            }
        }
        else { Write-Host 'Unavailable-font case not exercised: every candidate font is installed.' }
        Write-Host 'Appearance surface tint, gallery keyboard selection, PNG/JPEG import, cancellation, invalid files, restart and asset feedback passed.'
    }
    catch {
        Write-Host "Appearance asset failure: $_"
        Write-Host "Saved appearance: $(Get-Content -LiteralPath $appearancePath -Raw)"
        $assetStatus = Find-SidebarElement AutomationId AppearanceAssetStatus -Optional
        if ($assetStatus) { Write-Host "Appearance asset status: '$($assetStatus.Current.Name)'." }
        $focused = [System.Windows.Automation.AutomationElement]::FocusedElement
        Write-Host "Keyboard focus: '$($focused.Current.Name)' [$($focused.Current.AutomationId)]."
        $foreground = [UiReviewNativeWindow]::GetForegroundWindow()
        if ($foreground -ne [IntPtr]::Zero -and $foreground -ne $windowHandle) {
            $dialog = [System.Windows.Automation.AutomationElement]::FromHandle($foreground)
            Write-Host "Foreground dialog: '$($dialog.Current.Name)' [$($dialog.Current.ClassName)]."
            foreach ($element in $dialog.FindAll([System.Windows.Automation.TreeScope]::Descendants,
                [System.Windows.Automation.Condition]::TrueCondition)) {
                Write-Host "Dialog element: '$($element.Current.Name)' [$($element.Current.AutomationId)] $($element.Current.ControlType.ProgrammaticName); patterns=$($element.GetSupportedPatterns().ProgrammaticName -join ',')."
            }
        }
        $Name = 'appearance-assets-failure'
        Save-SidebarAppearance $Name
        throw
    }
    finally {
        $foreground = [UiReviewNativeWindow]::GetForegroundWindow()
        if ($foreground -ne [IntPtr]::Zero -and $foreground -ne $windowHandle -and
            [System.Windows.Automation.AutomationElement]::FromHandle($foreground).Current.ClassName -eq '#32770') {
            [SidebarReviewKeyboard]::Tap(0x1B)
            Start-Sleep -Milliseconds 200
            $foreground = [UiReviewNativeWindow]::GetForegroundWindow()
            if ($foreground -ne [IntPtr]::Zero -and $foreground -ne $windowHandle -and
                [System.Windows.Automation.AutomationElement]::FromHandle($foreground).Current.ClassName -eq '#32770') {
                [SidebarReviewKeyboard]::Tap(0x1B)
            }
            $null = Wait-UiRegressionState -Description 'dismiss file picker before appearance cleanup' -Condition {
                [UiReviewNativeWindow]::GetForegroundWindow() -eq $windowHandle
            }
        }
        Stop-SidebarApp
        $env:FINGVIBE_UI_REVIEW_APPEARANCE = $savedAppearance
        Start-SidebarApp
        Set-SidebarWindowWidth $expandedWidth
    }
}
