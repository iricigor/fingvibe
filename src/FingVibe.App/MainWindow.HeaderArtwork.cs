using System.Diagnostics;
using System.Numerics;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;

namespace FingVibe.App;

public sealed partial class MainWindow
{
    // Decorative artwork draws at a fixed size, overflowing the window's right edge rather than shrinking.
    private const float HeaderArtworkWidth = 1320;
    private const float HeaderArtworkHeight = 132;
    private const float HeaderArtworkEdgeFade = 140;
    private const float HeaderArtworkTopInset = 4;
    private const float HeaderArtworkTopFade = 8;
    private const double HeaderArtworkMinimumWindowWidth = 1000;
    private const double HeaderArtworkGap = 40;
    private SpriteVisual? _headerArtwork;
    private SpriteVisual? _headerArtworkOutput;
    private CompositionVisualSurface? _headerArtworkVisualSurface;
    private CompositionLinearGradientBrush? _headerArtworkTopMask;
    private CompositionLinearGradientBrush? _headerArtworkMask;
    private CompositionColorGradientStop? _headerArtworkFadeStart;
    private CompositionColorGradientStop? _headerArtworkFadeEnd;
    private LoadedImageSurface? _headerArtworkSurface;
    private string? _loadedHeaderImage;
    private bool _headerImageReady;

    private void InitializeHeaderArtwork()
    {
        try
        {
            var compositor = ElementCompositionPreview.GetElementVisual(HeaderArtworkHost).Compositor;

            // The mask fades the artwork where the window edge cuts it off.
            _headerArtworkMask = compositor.CreateLinearGradientBrush();
            _headerArtworkMask.StartPoint = new Vector2(0, 0.5f);
            _headerArtworkMask.EndPoint = new Vector2(1, 0.5f);
            _headerArtworkFadeStart = compositor.CreateColorGradientStop(0.9f, Colors.White);
            _headerArtworkFadeEnd = compositor.CreateColorGradientStop(1, Colors.White);
            _headerArtworkMask.ColorStops.Add(compositor.CreateColorGradientStop(0, Colors.White));
            _headerArtworkMask.ColorStops.Add(_headerArtworkFadeStart);
            _headerArtworkMask.ColorStops.Add(_headerArtworkFadeEnd);

            var masked = compositor.CreateMaskBrush();
            masked.Source = compositor.CreateSurfaceBrush();
            masked.Mask = _headerArtworkMask;
            _headerArtwork = compositor.CreateSpriteVisual();
            _headerArtwork.Brush = masked;
            _headerArtwork.Size = new Vector2(HeaderArtworkWidth, HeaderArtworkHeight);

            // A visual surface lets independent top and right masks combine without nesting mask brushes.
            _headerArtworkVisualSurface = compositor.CreateVisualSurface();
            _headerArtworkVisualSurface.SourceVisual = _headerArtwork;
            _headerArtworkVisualSurface.SourceSize = _headerArtwork.Size;
            _headerArtworkTopMask = compositor.CreateLinearGradientBrush();
            _headerArtworkTopMask.MappingMode = CompositionMappingMode.Absolute;
            _headerArtworkTopMask.StartPoint = Vector2.Zero;
            _headerArtworkTopMask.EndPoint = new Vector2(0, HeaderArtworkTopFade);
            _headerArtworkTopMask.ColorStops.Add(compositor.CreateColorGradientStop(0, Colors.Transparent));
            _headerArtworkTopMask.ColorStops.Add(compositor.CreateColorGradientStop(1, Colors.White));
            var topMasked = compositor.CreateMaskBrush();
            topMasked.Source = compositor.CreateSurfaceBrush(_headerArtworkVisualSurface);
            topMasked.Mask = _headerArtworkTopMask;
            _headerArtworkOutput = compositor.CreateSpriteVisual();
            _headerArtworkOutput.Brush = topMasked;
            _headerArtworkOutput.Size = _headerArtwork.Size;
            ElementCompositionPreview.SetElementChildVisual(HeaderArtworkHost, _headerArtworkOutput);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                                        or ArgumentException or InvalidOperationException
                                        or System.Runtime.InteropServices.COMException)
        {
            // Decoration is optional; the shell stays fully usable without it.
            Debug.WriteLine(exception);
            _headerImageError = "Header artwork is unavailable. Try selecting an image again.";
            UpdateAppearanceAssetStatus();
            HeaderArtworkHost.Visibility = Visibility.Collapsed;
            return;
        }

        RootGrid.SizeChanged += (_, _) => UpdateHeaderArtwork();
        AppIdentityRow.SizeChanged += (_, _) => UpdateHeaderArtwork();
        AppTitleBar.SizeChanged += (_, _) => UpdateHeaderArtwork();
        Closed += (_, _) =>
        {
            _headerArtworkSurface?.Dispose();
            _headerArtworkOutput?.Brush?.Dispose();
            _headerArtworkOutput?.Dispose();
            _headerArtworkTopMask?.Dispose();
            _headerArtworkVisualSurface?.Dispose();
            _headerArtworkMask?.Dispose();
            _headerArtwork?.Dispose();
        };
        UpdateHeaderArtwork();
    }

    private void UpdateHeaderArtwork()
    {
        var palette = AppearancePalette.For(_appearance);
        var accent = AppearancePalette.PrimaryColor(_appearance);
        var gradient = (LinearGradientBrush)HeaderAccentHost.Resources["HeaderAccentBrush"];
        gradient.GradientStops[0].Color = Windows.UI.Color.FromArgb(
            palette.IsDark ? (byte)32 : (byte)20, (byte)(accent >> 16), (byte)(accent >> 8), (byte)accent);
        gradient.GradientStops[1].Color = Windows.UI.Color.FromArgb(
            0, (byte)(accent >> 16), (byte)(accent >> 8), (byte)accent);
        HeaderAccentHost.Visibility = _accessibilitySettings.HighContrast ? Visibility.Collapsed : Visibility.Visible;
        if (_headerArtwork is null || _headerArtworkOutput is null || _headerArtworkVisualSurface is null
            || _headerArtworkFadeStart is null || _headerArtworkFadeEnd is null)
        {
            return;
        }
        if (_loadedHeaderImage != _appearance.HeaderImage)
            LoadHeaderArtwork();

        var left = AppIdentityRow.ActualWidth + HeaderArtworkGap;
        var available = RootGrid.ActualWidth - left;
        var visible = _headerImageReady && _appearance.HeaderImage != "none"
            && !_accessibilitySettings.HighContrast && RootGrid.ActualWidth >= HeaderArtworkMinimumWindowWidth
            && available > HeaderArtworkEdgeFade;
        HeaderArtworkHost.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        if (!visible)
        {
            return;
        }

        // Keep the original depth below the title bar as well as extending into it.
        var height = HeaderArtworkHeight + (float)AppTitleBar.ActualHeight - HeaderArtworkTopInset;
        var size = new Vector2(HeaderArtworkWidth, height);
        HeaderArtworkHost.Height = height;
        HeaderArtworkHost.Margin = new Thickness(left, HeaderArtworkTopInset, 0, 0);
        _headerArtwork.Size = _headerArtworkOutput.Size = _headerArtworkVisualSurface.SourceSize = size;
        // Fade the last stretch before the window edge, or leave the artwork's own soft edge when it fits.
        var edge = (float)Math.Min(1, available / HeaderArtworkWidth);
        _headerArtworkFadeStart.Offset = Math.Max(0, edge - HeaderArtworkEdgeFade / HeaderArtworkWidth);
        _headerArtworkFadeEnd.Offset = edge;
        _headerArtworkFadeEnd.Color = edge < 1 ? Colors.Transparent : Colors.White;
        _headerArtworkOutput.Opacity = palette.IsDark ? 0.32f : 0.6f;
    }

    private void LoadHeaderArtwork()
    {
        _loadedHeaderImage = _appearance.HeaderImage;
        _headerImageReady = false;
        _headerImageError = null;
        _headerArtworkSurface?.Dispose();
        _headerArtworkSurface = null;
        if (_appearance.HeaderImage == "none")
        {
            UpdateAppearanceAssetStatus();
            return;
        }
        try
        {
            var path = AppearanceAssets.HeaderPath(_appearance.HeaderImage);
            if (new FileInfo(path).Length > 10 * 1024 * 1024)
                throw new InvalidDataException("The saved image exceeds 10 MB.");
            // Own the compressed bytes so a new custom file can replace the old one during decoding.
            var stream = new MemoryStream(File.ReadAllBytes(path)).AsRandomAccessStream();
            LoadedImageSurface surface;
            try { surface = LoadedImageSurface.StartLoadFromStream(stream); }
            catch { stream.Dispose(); throw; }
            _headerArtworkSurface = surface;
            surface.LoadCompleted += (_, result) =>
            {
                stream.Dispose();
                if (_appearanceClosed || _headerArtworkSurface != surface) return;
                _headerImageReady = result.Status == LoadedImageSourceLoadStatus.Success;
                _headerImageError = _headerImageReady ? null : "The header image could not be decoded. Browse for another PNG or JPEG.";
                UpdateAppearanceAssetStatus();
                UpdateHeaderArtwork();
            };
            var compositor = _headerArtwork!.Compositor;
            var image = compositor.CreateSurfaceBrush(surface);
            // Fill the header band and crop overflow so custom photos neither stretch nor shrink to a tile.
            image.Stretch = CompositionStretch.UniformToFill;
            var masked = (CompositionMaskBrush)_headerArtwork.Brush;
            var previous = masked.Source;
            masked.Source = image;
            previous?.Dispose();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                                        or InvalidDataException or ArgumentException or InvalidOperationException
                                        or System.Runtime.InteropServices.COMException)
        {
            _headerImageError = $"Header image unavailable. Choose another image or None. {exception.Message}";
        }
        UpdateAppearanceAssetStatus();
    }
}
