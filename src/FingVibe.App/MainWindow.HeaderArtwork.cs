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
    private const double HeaderArtworkMinimumWindowWidth = 1000;
    private const double HeaderArtworkGap = 40;
    private SpriteVisual? _headerArtwork;
    private CompositionLinearGradientBrush? _headerArtworkMask;
    private CompositionColorGradientStop? _headerArtworkFadeStart;
    private CompositionColorGradientStop? _headerArtworkFadeEnd;
    private LoadedImageSurface? _headerArtworkSurface;

    private void InitializeHeaderArtwork()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Assets", "Header", "NetworkArchitecture.png");
        if (!File.Exists(path))
        {
            HeaderArtworkHost.Visibility = Visibility.Collapsed;
            return;
        }

        try
        {
            var compositor = ElementCompositionPreview.GetElementVisual(HeaderArtworkHost).Compositor;
            // Decoding is asynchronous, so the file stays open until the surface reports completion.
            var stream = File.OpenRead(path).AsRandomAccessStream();
            _headerArtworkSurface = LoadedImageSurface.StartLoadFromStream(stream);
            _headerArtworkSurface.LoadCompleted += (_, _) => stream.Dispose();
            var image = compositor.CreateSurfaceBrush(_headerArtworkSurface);
            image.Stretch = CompositionStretch.Fill;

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
            masked.Source = image;
            masked.Mask = _headerArtworkMask;
            _headerArtwork = compositor.CreateSpriteVisual();
            _headerArtwork.Brush = masked;
            _headerArtwork.Size = new Vector2(HeaderArtworkWidth, HeaderArtworkHeight);
            ElementCompositionPreview.SetElementChildVisual(HeaderArtworkHost, _headerArtwork);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                                        or ArgumentException or InvalidOperationException
                                        or System.Runtime.InteropServices.COMException)
        {
            // Decoration is optional; the shell stays fully usable without it.
            Debug.WriteLine(exception);
            HeaderArtworkHost.Visibility = Visibility.Collapsed;
            return;
        }

        RootGrid.SizeChanged += (_, _) => UpdateHeaderArtwork();
        AppIdentityRow.SizeChanged += (_, _) => UpdateHeaderArtwork();
        Closed += (_, _) =>
        {
            _headerArtworkSurface?.Dispose();
            _headerArtwork?.Dispose();
        };
        UpdateHeaderArtwork();
    }

    private void UpdateHeaderArtwork()
    {
        if (_headerArtwork is null || _headerArtworkFadeStart is null || _headerArtworkFadeEnd is null)
        {
            return;
        }

        var left = AppIdentityRow.ActualWidth + HeaderArtworkGap;
        var available = RootGrid.ActualWidth - left;
        var visible = !_accessibilitySettings.HighContrast && RootGrid.ActualWidth >= HeaderArtworkMinimumWindowWidth
            && available > HeaderArtworkEdgeFade;
        HeaderArtworkHost.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        if (!visible)
        {
            return;
        }

        HeaderArtworkHost.Margin = new Thickness(left, 0, 0, 0);
        // Fade the last stretch before the window edge, or leave the artwork's own soft edge when it fits.
        var edge = (float)Math.Min(1, available / HeaderArtworkWidth);
        _headerArtworkFadeStart.Offset = Math.Max(0, edge - HeaderArtworkEdgeFade / HeaderArtworkWidth);
        _headerArtworkFadeEnd.Offset = edge;
        _headerArtworkFadeEnd.Color = edge < 1 ? Colors.Transparent : Colors.White;
        _headerArtwork.Opacity = AppearancePalette.For(_appearance.Theme).IsDark ? 0.32f : 0.6f;
    }
}
