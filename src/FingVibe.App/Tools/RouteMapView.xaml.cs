using FingVibe.Core.RouteMap;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.System;
using Windows.UI.ViewManagement;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace FingVibe.App;

/// <summary>
/// Draws the bundled country outlines and a traced route. Outlines are one geometry moved by a transform; route
/// stops, links and labels are rebuilt in screen space on every change so marker sizes and stroke widths stay
/// constant while zooming.
/// </summary>
public sealed partial class RouteMapView : UserControl
{
    private const double GeometryUnits = 1024;
    private const double MarkerRadius = 6;
    private const double EmphasizedRadius = 9;
    private const double PanStep = 80;
    private const double FitPadding = 64;
    private const double WheelZoom = 1.25;
    private const double CountryLabelAcrossKm = 3000;
    private static IReadOnlyList<BasemapCountry>? s_countries;
    private static string? s_basemapError;

    private readonly UISettings _uiSettings = new();
    private readonly MatrixTransform _landTransform = new();
    private readonly Dictionary<string, TextBlock> _countryLabels = new();
    private MapViewport _viewport = MapViewport.World(1, 1);
    private bool _hasSize;
    private bool _userMoved;
    private RouteAnalysis? _analysis;
    private bool _excludeSuspicious = true;
    private bool _smooth = true;
    private int? _selectedHop;
    private string[] _themes = ["Dark", "Default"];
    private Point? _dragOrigin;
    private MapViewport _dragViewport;

    public RouteMapView()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            _uiSettings.ColorValuesChanged += UiSettings_ColorValuesChanged;
            Render();
        };
        Unloaded += (_, _) => _uiSettings.ColorValuesChanged -= UiSettings_ColorValuesChanged;
        ActualThemeChanged += (_, _) => Render();
    }

    public event EventHandler? ViewportChanged;

    public bool IsAtClosestZoom => _viewport.IsAtClosestZoom;

    public bool IsAtWorldZoom => _viewport.Scale <= MapViewport.MinimumScale(_viewport.Width, _viewport.Height) * 1.001;

    public double AcrossKm => _viewport.AcrossKm;

    public RouteDrawing? Drawing { get; private set; }

    public string? BasemapError => s_basemapError;

    public (double Km, double Pixels) ScaleBar(double maximumPixels) => _viewport.ScaleBar(maximumPixels);

    /// <summary>Controls drawn over the map; fitting and labels keep clear of them.</summary>
    public IList<FrameworkElement> Overlays { get; } = new List<FrameworkElement>();

    public void OverlaysChanged()
    {
        if (_userMoved) Render();
        else FitRoute();
    }

    public void SetRoute(RouteAnalysis? analysis)
    {
        _analysis = analysis;
        _selectedHop = null;
        _userMoved = false;
        FitRoute();
    }

    public void SetOptions(bool excludeSuspicious, bool smooth)
    {
        _excludeSuspicious = excludeSuspicious;
        _smooth = smooth;
        Render();
    }

    public void SelectHop(int? number)
    {
        _selectedHop = number;
        Render();
    }

    public void FitRoute()
    {
        if (!_hasSize) return;
        var points = _analysis?.MappedHops(_excludeSuspicious)
            .Select(hop => MapProjection.Project(hop.Location!.Latitude, hop.Location.Longitude)).ToArray() ?? [];
        _viewport = points.Length == 0
            ? MapViewport.World(_viewport.Width, _viewport.Height)
            : MapViewport.Fit(points, _viewport.Width, _viewport.Height, FitArea());
        Render();
    }

    private MapRect FitArea()
    {
        double width = _viewport.Width, height = _viewport.Height;
        double top = FitPadding, bottom = height - FitPadding;
        foreach (var overlay in OverlayRects())
        {
            if (overlay.Top < height / 2) top = Math.Max(top, overlay.Bottom + 16);
            else bottom = Math.Min(bottom, overlay.Top - 16);
        }
        // Small maps keep symmetric padding rather than squeezing the route into a sliver between controls.
        if (bottom - top < height / 3) (top, bottom) = (FitPadding, height - FitPadding);
        return new MapRect(FitPadding, top, Math.Max(1, width - 2 * FitPadding), Math.Max(1, bottom - top));
    }

    private IReadOnlyList<MapRect> OverlayRects()
    {
        var rects = new List<MapRect>();
        foreach (var overlay in Overlays)
        {
            if (overlay.Visibility != Visibility.Visible || overlay.ActualWidth < 1 || overlay.ActualHeight < 1) continue;
            try
            {
                var bounds = overlay.TransformToVisual(MapRoot).TransformBounds(new Rect(0, 0, overlay.ActualWidth, overlay.ActualHeight));
                rects.Add(new MapRect(bounds.X, bounds.Y, bounds.Width, bounds.Height));
            }
            catch (ArgumentException)
            {
                // An overlay that is not yet in the same visual tree has no bounds to avoid.
            }
        }
        return rects;
    }

    public void ZoomIn() => Apply(_viewport.ZoomBy(MapViewport.ZoomStep));

    public void ZoomOut() => Apply(_viewport.ZoomBy(1 / MapViewport.ZoomStep));

    protected override void OnKeyDown(KeyRoutedEventArgs e)
    {
        var handled = true;
        switch (e.Key)
        {
            case VirtualKey.Left: Apply(_viewport.PanBy(PanStep, 0)); break;
            case VirtualKey.Right: Apply(_viewport.PanBy(-PanStep, 0)); break;
            case VirtualKey.Up: Apply(_viewport.PanBy(0, PanStep)); break;
            case VirtualKey.Down: Apply(_viewport.PanBy(0, -PanStep)); break;
            case VirtualKey.Add or (VirtualKey)187: ZoomIn(); break;
            case VirtualKey.Subtract or (VirtualKey)189: ZoomOut(); break;
            case VirtualKey.Home: FitRoute(); break;
            default: handled = false; break;
        }
        e.Handled = handled;
        if (!handled) base.OnKeyDown(e);
    }

    private void Apply(MapViewport viewport)
    {
        _userMoved = true;
        _viewport = viewport;
        Render();
    }

    private void MapRoot_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        MapRoot.Clip = new RectangleGeometry { Rect = new Rect(0, 0, e.NewSize.Width, e.NewSize.Height) };
        if (e.NewSize.Width < 1 || e.NewSize.Height < 1) return;
        // The page is composed collapsed at startup, so the bundled outlines load on first display.
        EnsureBasemap();
        var first = !_hasSize;
        _hasSize = true;
        _viewport = _viewport.Resize(e.NewSize.Width, e.NewSize.Height);
        if (first || !_userMoved) FitRoute();
        else Render();
    }

    private void MapRoot_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        Focus(FocusState.Pointer);
        if (!e.GetCurrentPoint(MapRoot).Properties.IsLeftButtonPressed && e.Pointer.PointerDeviceType == PointerDeviceType.Mouse) return;
        _dragOrigin = e.GetCurrentPoint(MapRoot).Position;
        _dragViewport = _viewport;
        MapRoot.CapturePointer(e.Pointer);
        e.Handled = true;
    }

    private void MapRoot_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_dragOrigin is not { } origin) return;
        var position = e.GetCurrentPoint(MapRoot).Position;
        Apply(_dragViewport.PanBy(position.X - origin.X, position.Y - origin.Y));
        e.Handled = true;
    }

    private void MapRoot_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        _dragOrigin = null;
        MapRoot.ReleasePointerCapture(e.Pointer);
    }

    private void MapRoot_PointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(MapRoot);
        var factor = point.Properties.MouseWheelDelta > 0 ? WheelZoom : 1 / WheelZoom;
        Apply(_viewport.ZoomBy(factor, new MapPoint(point.Position.X, point.Position.Y)));
        e.Handled = true;
    }

    private void MapRoot_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        var position = e.GetPosition(MapRoot);
        Apply(_viewport.ZoomBy(MapViewport.ZoomStep, new MapPoint(position.X, position.Y)));
        e.Handled = true;
    }

    private void UiSettings_ColorValuesChanged(UISettings sender, object args) =>
        DispatcherQueue.TryEnqueue(Render);

    private void EnsureBasemap()
    {
        if (LandPath.Data is not null) return;
        if (s_countries is null && s_basemapError is null)
        {
            try
            {
                using var reader = File.OpenText(System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "RouteMap", "countries-50m.txt"));
                s_countries = WorldBasemap.Parse(reader);
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                s_basemapError = $"The bundled world map could not be loaded: {exception.Message}";
            }
        }
        if (s_countries is null) return;
        var geometry = new PathGeometry { FillRule = FillRule.EvenOdd, Transform = _landTransform };
        foreach (var ring in s_countries.SelectMany(country => country.Rings))
        {
            var points = ring.Select(point => MapProjection.Project(point.Latitude, point.Longitude) * GeometryUnits).ToArray();
            var figure = new PathFigure { StartPoint = new Point(points[0].X, points[0].Y), IsClosed = true };
            var polyline = new PolyLineSegment();
            for (var index = 1; index < points.Length; index++) polyline.Points.Add(new Point(points[index].X, points[index].Y));
            figure.Segments.Add(polyline);
            geometry.Figures.Add(figure);
        }
        LandPath.Data = geometry;
    }

    private void Render()
    {
        if (!_hasSize || !IsLoaded) return;
        _themes = new AccessibilitySettings().HighContrast ? ["HighContrast"]
            : ActualTheme == ElementTheme.Light ? ["Light"] : ["Dark", "Default"];
        MapRoot.Background = Brush("RouteMapWaterBrush");
        LandPath.Fill = Brush("RouteMapLandBrush");
        LandPath.Stroke = Brush("RouteMapBorderBrush");
        var origin = _viewport.ToScreen(default);
        var scale = _viewport.Scale / GeometryUnits;
        _landTransform.Matrix = new Matrix(scale, 0, 0, scale, origin.X, origin.Y);
        var occupied = RenderRoute();
        RenderCountryLabels(occupied);
        ViewportChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Names countries when zoomed in, hiding names that would collide with the route or map controls.</summary>
    private void RenderCountryLabels(IReadOnlyList<MapRect> occupied)
    {
        var visible = new HashSet<string>();
        var placed = new List<MapRect>(occupied);
        if (s_countries is not null && _viewport.AcrossKm < CountryLabelAcrossKm)
        {
            foreach (var country in s_countries)
            {
                var point = _viewport.ToScreen(MapProjection.Project(country.LabelLatitude, country.LabelLongitude));
                if (point.X < 0 || point.Y < 0 || point.X > _viewport.Width || point.Y > _viewport.Height) continue;
                if (!_countryLabels.TryGetValue(country.Name, out var label))
                {
                    label = new TextBlock
                    {
                        Text = country.Name.ToUpperInvariant(),
                        FontSize = 11,
                        CharacterSpacing = 60,
                        FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
                    };
                    _countryLabels[country.Name] = label;
                    CountryLabelLayer.Children.Add(label);
                }
                label.Foreground = Brush("RouteMapCountryLabelBrush");
                label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                var bounds = new MapRect(point.X - label.DesiredSize.Width / 2, point.Y - label.DesiredSize.Height / 2,
                    label.DesiredSize.Width, label.DesiredSize.Height);
                if (placed.Any(other => other.Intersects(bounds))) continue;
                placed.Add(bounds);
                Canvas.SetLeft(label, bounds.Left);
                Canvas.SetTop(label, bounds.Top);
                visible.Add(country.Name);
            }
        }
        foreach (var (name, label) in _countryLabels)
            label.Visibility = visible.Contains(name) ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Draws the route and returns the screen areas its markers, labels and map controls occupy.</summary>
    private IReadOnlyList<MapRect> RenderRoute()
    {
        RouteLayer.Children.Clear();
        Drawing = null;
        var occupied = new List<MapRect>(OverlayRects());
        if (_analysis is null)
        {
            AutomationProperties.SetItemStatus(this, "No route traced yet.");
            return occupied;
        }
        var drawing = RouteStopLayout.Build(_analysis, _excludeSuspicious,
            location => _viewport.ToScreen(MapProjection.Project(location.Latitude, location.Longitude)),
            2 * MarkerRadius + 3);
        Drawing = drawing;
        var points = drawing.Path.Select(index => drawing.Stops[index].Position).ToArray();
        var obstacles = drawing.Stops.Select(stop => new MapObstacle(stop.Position,
            stop.IsEmphasized ? RouteCurveBuilder.EmphasizedClearance : RouteCurveBuilder.StopClearance)).ToArray();
        var segments = RouteCurveBuilder.Build(points, _smooth, obstacles);

        var route = Brush("RouteMapRouteBrush");
        var casing = Brush("RouteMapCasingBrush");
        var suspicious = Brush("RouteMapSuspiciousBrush");
        for (var index = 0; index < segments.Count; index++)
        {
            var style = drawing.Links[index].Style;
            RouteLayer.Children.Add(LinkPath(segments[index], casing, 7, null));
            RouteLayer.Children.Add(LinkPath(segments[index], style == RouteLinkStyle.Suspicious ? suspicious : route, 3,
                style == RouteLinkStyle.Solid ? null : [1.6, 1.8]));
        }

        var labelRequests = new List<(RouteStop Stop, FrameworkElement Label, MapLabelRequest Request)>();
        foreach (var stop in drawing.Stops.OrderBy(stop => stop.IsEmphasized ? 1 : 0))
        {
            var radius = DrawMarker(stop);
            var label = StopLabel(stop);
            label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            labelRequests.Add((stop, label, new MapLabelRequest(stop.Position, radius + (stop.Cdn is null ? 0 : 16),
                label.DesiredSize.Width, label.DesiredSize.Height)));
        }
        var ordered = labelRequests.OrderBy(item => item.Stop.IsEmphasized ? 0 : 1).ToArray();
        var placements = MapLabelLayout.Place(ordered.Select(item => item.Request).ToArray(), _viewport.Width, _viewport.Height,
            occupied.ToArray());
        occupied.AddRange(placements.Select(placement => placement.Bounds));
        occupied.AddRange(ordered.Select(item => new MapRect(item.Request.Marker.X - item.Request.MarkerRadius,
            item.Request.Marker.Y - item.Request.MarkerRadius, 2 * item.Request.MarkerRadius, 2 * item.Request.MarkerRadius)));
        for (var index = 0; index < ordered.Length; index++)
        {
            var placement = placements[index];
            if (placement.LeaderStart.DistanceTo(placement.LeaderEnd) > 1)
            {
                RouteLayer.Children.Add(new Line
                {
                    X1 = placement.LeaderStart.X, Y1 = placement.LeaderStart.Y,
                    X2 = placement.LeaderEnd.X, Y2 = placement.LeaderEnd.Y,
                    Stroke = Brush("RouteMapLabelBorderBrush"), StrokeThickness = 1
                });
            }
            Canvas.SetLeft(ordered[index].Label, placement.Bounds.Left);
            Canvas.SetTop(ordered[index].Label, placement.Bounds.Top);
            RouteLayer.Children.Add(ordered[index].Label);
        }

        var mapped = drawing.Stops.Sum(stop => stop.Hops.Count);
        var excluded = _excludeSuspicious ? _analysis.Suspicious.Count : 0;
        AutomationProperties.SetItemStatus(this, mapped == 0
            ? "No hop could be located, so the map shows no route."
            : $"{drawing.Stops.Count} stops for {mapped} located hops."
              + (excluded > 0 ? $" {excluded} suspicious location{(excluded == 1 ? " is" : "s are")} excluded." : string.Empty)
              + (_smooth ? " Smoothed links." : " Straight links."));
        return occupied;
    }

    private static Path LinkPath(CubicSegment segment, Brush brush, double thickness, double[]? dashes)
    {
        var figure = new PathFigure { StartPoint = new Point(segment.Start.X, segment.Start.Y) };
        figure.Segments.Add(new BezierSegment
        {
            Point1 = new Point(segment.Control1.X, segment.Control1.Y),
            Point2 = new Point(segment.Control2.X, segment.Control2.Y),
            Point3 = new Point(segment.End.X, segment.End.Y)
        });
        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        var path = new Path
        {
            Data = geometry, Stroke = brush, StrokeThickness = thickness,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round
        };
        if (dashes is not null)
        {
            path.StrokeDashArray = [.. dashes];
            path.StrokeDashCap = PenLineCap.Round;
        }
        return path;
    }

    /// <summary>Draws one stop and returns the radius that labels must avoid.</summary>
    private double DrawMarker(RouteStop stop)
    {
        var center = stop.Position;
        var route = Brush("RouteMapRouteBrush");
        var casing = Brush("RouteMapCasingBrush");
        var reached = Brush("RouteMapReachedBrush");
        var markerBrush = stop.IsSuspicious ? Brush("RouteMapSuspiciousBrush") : route;
        var radius = MarkerRadius;
        switch (stop.Role)
        {
            case RouteStopRole.Start:
                Circle(center, EmphasizedRadius + 1.5, null, casing, 3);
                Circle(center, EmphasizedRadius, Brush("RouteMapWaterBrush"), route, 3);
                radius = EmphasizedRadius + 2;
                break;
            case RouteStopRole.Destination:
                Circle(center, EmphasizedRadius + 4, null, reached, 2.5);
                Circle(center, EmphasizedRadius - 1, reached, casing, 2);
                radius = EmphasizedRadius + 5;
                break;
            case RouteStopRole.StartAndDestination:
                Circle(center, EmphasizedRadius + 4, Brush("RouteMapWaterBrush"), route, 3);
                Circle(center, EmphasizedRadius - 2, reached, casing, 1.5);
                radius = EmphasizedRadius + 5;
                break;
            default:
                Circle(center, MarkerRadius, markerBrush, casing, 2);
                break;
        }
        if (stop.Cdn is not null)
        {
            radius += 5;
            Circle(center, radius, null, Brush("RouteMapCdnBrush"), 2);
            var badge = new Border
            {
                Background = Brush("RouteMapLabelBackgroundBrush"),
                BorderBrush = Brush("RouteMapCdnBrush"),
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(6, 1, 6, 1),
                Child = new TextBlock { Text = "CDN", FontSize = 10, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = Brush("RouteMapLabelForegroundBrush") }
            };
            badge.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(badge, center.X - badge.DesiredSize.Width / 2);
            Canvas.SetTop(badge, center.Y - radius - 4 - badge.DesiredSize.Height);
            RouteLayer.Children.Add(badge);
        }
        if (_selectedHop is { } selected && stop.Hops.Any(hop => hop.Number == selected))
            Circle(center, radius + 5, null, Brush("RouteMapSelectionBrush"), 2.5);
        return radius;
    }

    private void Circle(MapPoint center, double radius, Brush? fill, Brush? stroke, double thickness)
    {
        var ellipse = new Ellipse
        {
            Width = 2 * radius, Height = 2 * radius, Fill = fill, Stroke = stroke, StrokeThickness = thickness
        };
        Canvas.SetLeft(ellipse, center.X - radius);
        Canvas.SetTop(ellipse, center.Y - radius);
        RouteLayer.Children.Add(ellipse);
    }

    private FrameworkElement StopLabel(RouteStop stop)
    {
        var foreground = Brush("RouteMapLabelForegroundBrush");
        var panel = new StackPanel { Spacing = 1 };
        if (stop.IsEmphasized)
        {
            panel.Children.Add(new TextBlock { Text = stop.City, FontSize = 14, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = foreground });
            panel.Children.Add(new TextBlock { Text = $"{stop.RoleText} · {stop.HopsText}", FontSize = 12, Foreground = foreground });
        }
        else
        {
            panel.Children.Add(new TextBlock { Text = stop.Label, FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = foreground });
        }
        if (stop.Cdn is { } cdn && stop.IsEmphasized)
            panel.Children.Add(new TextBlock { Text = $"{cdn.Name} · nearby copy (CDN)", FontSize = 12, Foreground = foreground });
        var emphasisBrush = stop.Role switch
        {
            RouteStopRole.Destination => Brush("RouteMapReachedBrush"),
            RouteStopRole.Start or RouteStopRole.StartAndDestination => Brush("RouteMapRouteBrush"),
            _ => Brush("RouteMapLabelBorderBrush")
        };
        return new Border
        {
            Background = Brush("RouteMapLabelBackgroundBrush"),
            BorderBrush = stop.Cdn is not null && stop.IsEmphasized ? Brush("RouteMapCdnBrush") : emphasisBrush,
            BorderThickness = new Thickness(stop.IsEmphasized ? 1.5 : 1),
            CornerRadius = new CornerRadius(4),
            Padding = stop.IsEmphasized ? new Thickness(10, 6, 10, 6) : new Thickness(8, 3, 8, 3),
            Child = panel
        };
    }

    private Brush Brush(string key)
    {
        foreach (var theme in _themes)
        {
            if (Resources.ThemeDictionaries.TryGetValue(theme, out var themed) && themed is ResourceDictionary dictionary
                && dictionary.TryGetValue(key, out var value) && value is Brush brush)
                return brush;
        }
        throw new InvalidOperationException($"Required Route map brush '{key}' is unavailable.");
    }
}
