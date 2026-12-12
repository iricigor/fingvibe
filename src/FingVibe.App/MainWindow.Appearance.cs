using System.Runtime.InteropServices;
using FingVibe.Core.Models;
using FingVibe.Core.Storage;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.Windows.Storage.Pickers;
using Windows.Graphics.Imaging;
using Windows.UI;
using Windows.UI.ViewManagement;

namespace FingVibe.App;

public sealed partial class MainWindow
{
    private const string AppearanceSaveFailure = "Appearance applied, but could not be saved for the next launch.";
    private const string HighContrastAppearanceHelp =
        "Windows high contrast colors currently apply. Your choice is saved for when high contrast ends.";
    // UI review keeps appearance in memory unless a check supplies an isolated store to cover persistence.
    private static string? ReviewAppearancePath => IsUiReview
        && Environment.GetEnvironmentVariable("FINGVIBE_UI_REVIEW_APPEARANCE") is { Length: > 0 } path ? path : null;
    private static bool PersistAppearance => !IsUiReview || ReviewAppearancePath is not null;
    private readonly AppearanceSettingsStore _appearanceStore = new(ReviewAppearancePath ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "FingVibe",
        "appearance.json"));
    private readonly AccessibilitySettings _accessibilitySettings = new();
    private readonly UISettings _uiSettings = new();
    private AppearanceSettings _appearance = new();
    private bool _appearanceReady;
    private bool _appearanceClosed;
    private string? _appearanceSaveError;
    private string? _headerImageError;
    private string? _fontError;
    private bool _browsingHeaderImage;
    private readonly FontFamily _defaultTextFont = (FontFamily)Application.Current.Resources["ContentControlThemeFontFamily"];
    private string? _appliedTextFont;

    private void InitializeAppearance()
    {
        _appearance = !PersistAppearance
            ? new AppearanceSettings(Theme: ThemeVariant.StandardDark)
            : _appearanceStore.Load(IsUiReview || Application.Current.RequestedTheme == ApplicationTheme.Dark
                ? ThemeVariant.StandardDark
                : ThemeVariant.StandardLight);
        SettingsPage.SetAppearance(_appearance);
        SettingsPage.HeaderImageBrowseRequested += BrowseHeaderImage;
        ApplyAppearance();
        MainNavigation.PaneOpening += (_, _) => UpdateNavigationPaneBackground(isPaneOpen: true);
        MainNavigation.PaneClosing += (_, _) => UpdateNavigationPaneBackground(isPaneOpen: false);
        MainNavigation.DisplayModeChanged += (_, _) => UpdateNavigationPaneBackground(MainNavigation.IsPaneOpen);
        _appearanceReady = true;
        // HighContrastChanged requires a CoreWindow, which WinUI desktop windows do not have.
        _uiSettings.ColorValuesChanged += Appearance_ColorValuesChanged;
        Closed += (_, _) =>
        {
            _appearanceClosed = true;
            _uiSettings.ColorValuesChanged -= Appearance_ColorValuesChanged;
        };
    }

    private void Appearance_ColorValuesChanged(UISettings sender, object args)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (!_appearanceClosed)
            {
                ApplyAppearance();
                RefreshVisibleResults();
            }
        });
    }

    private void AppearancePicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_appearanceReady || SettingsPage.SelectedAppearance is not { } appearance)
        {
            return;
        }

        _appearance = appearance;
        ApplyAppearance();
        SaveAppearance(fromShortcut: false);
    }

    private void TitleBarAppearanceButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_appearanceReady)
        {
            return;
        }

        _appearance = AppearanceModes.WithMode(_appearance, dark: !AppearanceModes.IsDark(_appearance.Theme))
            with { ColorPreset = AppearanceChoices.ColorId(_appearance) };
        SettingsPage.SetAppearance(_appearance);
        ApplyAppearance();
        SaveAppearance(fromShortcut: true);
    }

    private void SaveAppearance(bool fromShortcut)
    {
        if (!PersistAppearance)
        {
            return;
        }

        try
        {
            _appearanceStore.Save(_appearance);
            _appearanceSaveError = null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _appearanceSaveError = AppearanceSaveFailure;
        }

        SettingsPage.SaveError = _appearanceSaveError;
        UpdateAppearanceShortcut();
        if (fromShortcut && _appearanceSaveError is { } error)
        {
            FrameworkElementAutomationPeer.CreatePeerForElement(TitleBarAppearanceButton)?.RaiseNotificationEvent(
                AutomationNotificationKind.Other, AutomationNotificationProcessing.ImportantMostRecent,
                error, "AppearanceSaveError");
        }
    }

    private void UpdateAppearanceShortcut()
    {
        var dark = AppearanceModes.IsDark(_appearance.Theme);
        var mode = dark ? "Dark" : "Light";
        var highContrast = _accessibilitySettings.HighContrast;
        TitleBarAppearanceIcon.Glyph = dark ? "\uE708" : "\uE706";
        TitleBarAppearanceBadge.Visibility = _appearanceSaveError is null ? Visibility.Collapsed : Visibility.Visible;
        var name = $"Appearance mode: {mode}";
        var help = $"Switch to {(dark ? "Light" : "Dark")} mode."
            + (highContrast ? $" {HighContrastAppearanceHelp}" : string.Empty)
            + (_appearanceSaveError is { } error ? $" {error}" : string.Empty);
        AutomationProperties.SetName(TitleBarAppearanceButton, name);
        AutomationProperties.SetHelpText(TitleBarAppearanceButton, help);
        ToolTipService.SetToolTip(TitleBarAppearanceButton, $"{name}. {help}");
    }

    private void ApplyAppearance()
    {
        var palette = AppearancePalette.For(_appearance);
        var resources = (ResourceDictionary)Application.Current.Resources.ThemeDictionaries[
            palette.IsDark ? "Dark" : "Light"];
        SetAppearanceBrush(resources, "ScannerHeaderBackgroundBrush", palette.Header);
        SetAppearanceBrush(resources, "ScannerCardBorderBrush", palette.Border);
        SetAppearanceBrush(resources, "CardBackgroundFillColorDefaultBrush", palette.Card);
        SetAppearanceBrush(resources, "ControlFillColorDefaultBrush", palette.Control);
        SetAppearanceBrush(resources, "ControlFillColorSecondaryBrush", palette.Hover);
        SetAppearanceBrush(resources, "ControlFillColorTertiaryBrush", palette.Pressed);
        var availableFont = AppearanceAssets.IsFontAvailable(_appearance.Font);
        var font = availableFont && _appearance.Font != "Default" ? _appearance.Font : "Default";
        var requestedTheme = palette.IsDark ? ElementTheme.Dark : ElementTheme.Light;
        if (_appliedTextFont != font)
        {
            var family = font == "Default" ? _defaultTextFont : new FontFamily(font);
            Application.Current.Resources["ContentControlThemeFontFamily"] = family;
            AppearanceRoot.FontFamily = family;
            // FontFamily resources are immutable. Re-evaluate existing ThemeResource references when the font changes.
            if (_appliedTextFont is not null && AppearanceRoot.RequestedTheme == requestedTheme)
                AppearanceRoot.RequestedTheme = RootGrid.RequestedTheme =
                    requestedTheme == ElementTheme.Dark ? ElementTheme.Light : ElementTheme.Dark;
            _appliedTextFont = font;
        }
        // System backdrops take light/dark from the window's root content, so the theme belongs on AppearanceRoot.
        AppearanceRoot.RequestedTheme = RootGrid.RequestedTheme = requestedTheme;
        _fontError = availableFont ? null : $"The font {_appearance.Font} is unavailable. Default Windows text is used.";
        var rowBackground = (ResultRowBackgroundConverter)Application.Current.Resources["ResultRowBackgroundConverter"];
        rowBackground.AlternateBackground.Color = _accessibilitySettings.HighContrast
            ? Color.FromArgb(0, 0, 0, 0)
            : Color.FromArgb(255, (byte)(palette.AlternateRow >> 16),
                (byte)(palette.AlternateRow >> 8), (byte)palette.AlternateRow);
        UpdateBuildRibbonColors();
        RoomMapPage.RefreshAppearance();
        OverviewPage.RefreshAppearance();

        var hasBackdrop = ApplyWindowBackdrop();
        UpdateNavigationPaneBackground(MainNavigation.IsPaneOpen);
        SettingsPage.MaterialStatus = _accessibilitySettings.HighContrast
            ? "High contrast is active; Windows system colors are used instead of materials."
            : _appearance.Backdrop != WindowBackdrop.Solid && !hasBackdrop
                ? "This material is unavailable. A solid background is used; your choice is kept."
                : null;
        UpdateAppearanceShortcut();
        UpdateTitleBarColors();
        UpdateHeaderArtwork();
        UpdateAppearanceAssetStatus();
    }

    private void UpdateTitleBarColors()
    {
        if (_titleBarClosed)
        {
            return;
        }

        var highContrast = _accessibilitySettings.HighContrast;
        var palette = AppearancePalette.For(_appearance);
        var background = highContrast ? _uiSettings.GetColorValue(UIColorType.Background)
            : Color.FromArgb(255, (byte)(palette.Page >> 16), (byte)(palette.Page >> 8), (byte)palette.Page);
        var foreground = highContrast ? _uiSettings.GetColorValue(UIColorType.Foreground)
            : CompositeTitleBarColor(((SolidColorBrush)AppTitleBar.Resources["TitleBarForegroundBrush"]).Color, background);
        var inactive = highContrast ? foreground
            : CompositeTitleBarColor(((SolidColorBrush)AppTitleBar.Resources["TitleBarSecondaryBrush"]).Color, background);
        var hover = highContrast ? foreground
            : Color.FromArgb(255, (byte)(palette.Hover >> 16), (byte)(palette.Hover >> 8), (byte)palette.Hover);
        var pressed = highContrast ? foreground
            : Color.FromArgb(255, (byte)(palette.Pressed >> 16), (byte)(palette.Pressed >> 8), (byte)palette.Pressed);
        ((SolidColorBrush)AppTitleBar.Resources["ScanActionBackgroundBrush"]).Color = highContrast ? background
            : Color.FromArgb(255, (byte)(palette.Control >> 16), (byte)(palette.Control >> 8), (byte)palette.Control);
        var accent = AppearancePalette.PrimaryColor(_appearance);
        var border = CompositeTitleBarColor(
            Color.FromArgb(160, (byte)(accent >> 16), (byte)(accent >> 8), (byte)accent), foreground);
        ((SolidColorBrush)AppTitleBar.Resources["ScanActionBorderBrush"]).Color = highContrast ? foreground
            : Color.FromArgb(160, border.R, border.G, border.B);
        // Share the window's tinted material instead of painting a second, opaque header palette over it.
        AppTitleBar.Background = new SolidColorBrush(highContrast ? background : Color.FromArgb(0, 0, 0, 0));
        TitleBarAppName.Foreground = new SolidColorBrush(_titleBarActive ? foreground : inactive);
        TitleBarBuildText.Foreground = new SolidColorBrush(inactive);
        foreach (var button in new[] { TitleBarAppearanceButton, TitleBarMinimizeButton, TitleBarMaximizeButton, TitleBarCloseButton })
        {
            button.Foreground = new SolidColorBrush(_titleBarActive ? foreground : inactive);
        }
        ((SolidColorBrush)AppTitleBar.Resources["ButtonBackgroundPointerOver"]).Color = hover;
        ((SolidColorBrush)AppTitleBar.Resources["ButtonBackgroundPressed"]).Color = pressed;
        ((SolidColorBrush)AppTitleBar.Resources["ButtonForegroundPointerOver"]).Color = highContrast ? background : foreground;
        ((SolidColorBrush)AppTitleBar.Resources["ButtonForegroundPressed"]).Color = highContrast ? background : foreground;
        ((SolidColorBrush)TitleBarCloseButton.Resources["ButtonBackgroundPointerOver"]).Color = highContrast
            ? foreground : Color.FromArgb(255, 196, 43, 28);
        ((SolidColorBrush)TitleBarCloseButton.Resources["ButtonBackgroundPressed"]).Color = highContrast
            ? foreground : Color.FromArgb(255, 181, 37, 25);
        ((SolidColorBrush)TitleBarCloseButton.Resources["ButtonForegroundPointerOver"]).Color = highContrast
            ? background : Color.FromArgb(255, 255, 255, 255);
        ((SolidColorBrush)TitleBarCloseButton.Resources["ButtonForegroundPressed"]).Color = highContrast
            ? background : Color.FromArgb(255, 255, 255, 255);
    }

    private static Color CompositeTitleBarColor(Color foreground, Color background) =>
        Color.FromArgb(255,
            (byte)((foreground.R * foreground.A + background.R * (255 - foreground.A)) / 255),
            (byte)((foreground.G * foreground.A + background.G * (255 - foreground.A)) / 255),
            (byte)((foreground.B * foreground.A + background.B * (255 - foreground.A)) / 255));

    private void UpdateNavigationPaneBackground(bool isPaneOpen)
    {
        var brush = (SolidColorBrush)MainNavigation.Resources["NavigationViewDefaultPaneBackground"];
        var isOverlay = isPaneOpen && MainNavigation.DisplayMode != NavigationViewDisplayMode.Expanded;
        // Only overlay panes need an opaque surface so page content cannot bleed through the menu.
        if (_accessibilitySettings.HighContrast)
        {
            brush.Color = isOverlay ? _uiSettings.GetColorValue(UIColorType.Background) : Color.FromArgb(0, 0, 0, 0);
            ((SolidColorBrush)MainNavigation.Resources["NavigationViewContentBackground"]).Color =
                _uiSettings.GetColorValue(UIColorType.Background);
            ((SolidColorBrush)MainNavigation.Resources["NavigationViewContentGridBorderBrush"]).Color =
                _uiSettings.GetColorValue(UIColorType.Foreground);
        }
        else
        {
            var palette = AppearancePalette.For(_appearance);
            var resources = (ResourceDictionary)Application.Current.Resources.ThemeDictionaries[
                palette.IsDark ? "Dark" : "Light"];
            // Keep the selected color over materials as well as solid backgrounds. Opening an overlay pane
            // must not change the rest of the window's tint.
            SetAppearanceBrush(resources, "ScannerPageBackgroundBrush", palette.Page,
                SystemBackdrop is null ? (byte)255 : (byte)0xB3);
            SetAppearanceBrush(MainNavigation.Resources, "NavigationViewDefaultPaneBackground",
                palette.Page, isOverlay ? (byte)255 : (byte)0);
            // The rounded content surface is 70% opaque, so the header artwork shows faintly through it.
            SetAppearanceBrush(MainNavigation.Resources, "NavigationViewContentBackground", palette.Card, 0xB3);
            SetAppearanceBrush(MainNavigation.Resources, "NavigationViewContentGridBorderBrush", palette.Border, 0x80);
        }
    }

    private bool ApplyWindowBackdrop()
    {
        try
        {
            // Disconnect the old composition target before connecting a different material.
            SystemBackdrop = null;
            if (_accessibilitySettings.HighContrast)
            {
                return false;
            }

            SystemBackdrop = _appearance.Backdrop switch
            {
                WindowBackdrop.Mica when MicaController.IsSupported() =>
                    new MicaBackdrop { Kind = MicaKind.Base },
                WindowBackdrop.MicaAlt when MicaController.IsSupported() =>
                    new MicaBackdrop { Kind = MicaKind.BaseAlt },
                WindowBackdrop.Acrylic when DesktopAcrylicController.IsSupported() =>
                    new DesktopAcrylicBackdrop(),
                WindowBackdrop.ThinAcrylic when DesktopAcrylicController.IsSupported() =>
                    new ThinAcrylicBackdrop(),
                _ => null
            };
            return SystemBackdrop is not null;
        }
        catch (Exception exception) when (exception is COMException or ArgumentException
                                        or InvalidOperationException or NotSupportedException)
        {
            SystemBackdrop = null;
            return false;
        }
    }

    private static void SetAppearanceBrush(ResourceDictionary resources, string key, uint rgb, byte alpha = 255)
    {
        ((SolidColorBrush)resources[key]).Color = Color.FromArgb(
            alpha, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    }

    private void UpdateAppearanceAssetStatus() =>
        SettingsPage.SetAppearanceAssetStatus(string.Join(" ", new[] { _headerImageError, _fontError }
            .Where(message => message is not null)) is { Length: > 0 } status ? status : null);

    private async void BrowseHeaderImage(object? sender, EventArgs e)
    {
        if (_browsingHeaderImage) return;
        _browsingHeaderImage = true;
        string? temporary = null;
        var operation = "select the image";
        try
        {
            var picker = new FileOpenPicker(AppWindow.Id) { SuggestedStartLocation = PickerLocationId.PicturesLibrary };
            picker.FileTypeFilter.Add(".png");
            picker.FileTypeFilter.Add(".jpg");
            picker.FileTypeFilter.Add(".jpeg");
            var file = await picker.PickSingleFileAsync();
            if (file is null || _appearanceClosed) return;
            operation = "open the selected image";
            using var input = File.OpenRead(file.Path);
            using var source = input.AsRandomAccessStream();
            if (source.Size > 10 * 1024 * 1024)
                throw new InvalidDataException("Choose a PNG or JPEG smaller than 10 MB.");
            operation = "decode the selected image";
            var decoder = await BitmapDecoder.CreateAsync(source);
            if (decoder.DecoderInformation.CodecId != BitmapDecoder.PngDecoderId
                && decoder.DecoderInformation.CodecId != BitmapDecoder.JpegDecoderId)
                throw new InvalidDataException("Choose a PNG or JPEG image.");
            if (decoder.PixelWidth == 0 || decoder.PixelHeight == 0
                || (ulong)decoder.PixelWidth * decoder.PixelHeight > 16_000_000)
                throw new InvalidDataException("Choose an image with at most 16 megapixels.");
            // Force decoding before replacing a previously valid custom image.
            await decoder.GetPixelDataAsync();
            input.Position = 0;
            operation = "save the validated image";
            var destination = AppearanceAssets.CustomHeaderPath;
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
            using (var output = File.Create(temporary))
                await input.CopyToAsync(output);
            if (_appearanceClosed) return;
            File.Move(temporary, destination, overwrite: true);
            _appearance = _appearance with { HeaderImage = "custom" };
            _loadedHeaderImage = null;
            SettingsPage.RefreshCustomHeaderPreview();
            SettingsPage.SetAppearance(_appearance);
            ApplyAppearance();
            SaveAppearance(fromShortcut: false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                                        or InvalidDataException or ArgumentException or COMException)
        {
            if (_appearanceClosed) return;
            var detail = string.IsNullOrWhiteSpace(exception.Message)
                ? $"Windows could not {operation} ({exception.GetType().Name}, 0x{exception.HResult:X8})."
                : exception.Message;
            _headerImageError = $"The header image was not changed. {detail}";
            UpdateAppearanceAssetStatus();
        }
        finally
        {
            try
            {
                if (temporary is not null && File.Exists(temporary)) File.Delete(temporary);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // A leftover temporary copy is harmless; the next import uses a new name.
            }
            _browsingHeaderImage = false;
        }
    }
}
