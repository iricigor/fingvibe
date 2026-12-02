namespace FingVibe.Core.RouteMap;

public readonly record struct MapPoint(double X, double Y)
{
    public static MapPoint operator +(MapPoint a, MapPoint b) => new(a.X + b.X, a.Y + b.Y);
    public static MapPoint operator -(MapPoint a, MapPoint b) => new(a.X - b.X, a.Y - b.Y);
    public static MapPoint operator *(MapPoint a, double factor) => new(a.X * factor, a.Y * factor);
    public double Length => Math.Sqrt(X * X + Y * Y);
    public double DistanceTo(MapPoint other) => (this - other).Length;
    public MapPoint Normalized => Length < 1e-9 ? default : this * (1 / Length);
    public double Dot(MapPoint other) => X * other.X + Y * other.Y;
}

public readonly record struct MapRect(double Left, double Top, double Width, double Height)
{
    public double Right => Left + Width;
    public double Bottom => Top + Height;
    public bool Intersects(MapRect other) =>
        Left < other.Right && other.Left < Right && Top < other.Bottom && other.Top < Bottom;
    public double OverlapArea(MapRect other) =>
        Math.Max(0, Math.Min(Right, other.Right) - Math.Max(Left, other.Left))
        * Math.Max(0, Math.Min(Bottom, other.Bottom) - Math.Max(Top, other.Top));
    public MapPoint Nearest(MapPoint point) =>
        new(Math.Clamp(point.X, Left, Right), Math.Clamp(point.Y, Top, Bottom));
    public bool IntersectsCircle(MapPoint center, double radius) => Nearest(center).DistanceTo(center) < radius;
}

/// <summary>Web Mercator in world units: x and y run from 0 to 1 across the world.</summary>
public static class MapProjection
{
    public const double MaximumLatitude = 85.05112878;
    public const double EquatorKm = 40075.017;

    public static MapPoint Project(double latitude, double longitude)
    {
        var clamped = Math.Clamp(latitude, -MaximumLatitude, MaximumLatitude) * Math.PI / 180;
        return new((longitude + 180) / 360, (1 - Math.Log(Math.Tan(Math.PI / 4 + clamped / 2)) / Math.PI) / 2);
    }

    public static double Latitude(double y) => Math.Atan(Math.Sinh(Math.PI * (1 - 2 * y))) * 180 / Math.PI;

    /// <summary>Ground kilometres represented by one world unit along a parallel at <paramref name="y"/>.</summary>
    public static double KmPerUnit(double y) => EquatorKm * Math.Cos(Latitude(y) * Math.PI / 180);
}

/// <summary>A zoom/pan state. Scale is screen pixels per world unit; the closest zoom shows about 1,000 km across.</summary>
public readonly record struct MapViewport(double CenterX, double CenterY, double Scale, double Width, double Height)
{
    public const double ClosestAcrossKm = 1000;
    public const double ZoomStep = 1.5;

    public MapPoint ToScreen(MapPoint world) =>
        new((world.X - CenterX) * Scale + Width / 2, (world.Y - CenterY) * Scale + Height / 2);

    public MapPoint ToWorld(MapPoint screen) =>
        new((screen.X - Width / 2) / Scale + CenterX, (screen.Y - Height / 2) / Scale + CenterY);

    public double AcrossKm => Width / Scale * MapProjection.KmPerUnit(CenterY);

    public double MaximumScale => MaximumScaleAt(CenterY, Width);

    public bool IsAtClosestZoom => Scale >= MaximumScale * 0.999;

    public double PixelsPerKm => Scale / MapProjection.KmPerUnit(CenterY);

    public static double MaximumScaleAt(double centerY, double width) =>
        Math.Max(1, width) * MapProjection.KmPerUnit(centerY) / ClosestAcrossKm;

    public static double MinimumScale(double width, double height) => Math.Max(1, Math.Min(width, height));

    public static MapViewport World(double width, double height) =>
        new(0.5, 0.5, Math.Max(1, width), width, height);

    public MapViewport Clamp()
    {
        var y = Math.Clamp(CenterY, 0, 1);
        var scale = Math.Clamp(Scale, MinimumScale(Width, Height), Math.Max(MinimumScale(Width, Height), MaximumScaleAt(y, Width)));
        return this with { CenterX = Math.Clamp(CenterX, 0, 1), CenterY = y, Scale = scale };
    }

    public MapViewport Resize(double width, double height) =>
        (this with { Scale = Scale * width / Math.Max(1, Width), Width = width, Height = height }).Clamp();

    /// <summary>Zooms around a screen anchor so the world point under it stays put, within the zoom limits.</summary>
    public MapViewport ZoomBy(double factor, MapPoint? anchor = null)
    {
        var pivot = anchor ?? new MapPoint(Width / 2, Height / 2);
        var world = ToWorld(pivot);
        var zoomed = (this with { Scale = Scale * factor }).Clamp();
        var center = new MapPoint(world.X - (pivot.X - Width / 2) / zoomed.Scale, world.Y - (pivot.Y - Height / 2) / zoomed.Scale);
        return (zoomed with { CenterX = center.X, CenterY = center.Y }).Clamp();
    }

    public MapViewport PanBy(double dx, double dy) =>
        (this with { CenterX = CenterX - dx / Scale, CenterY = CenterY - dy / Scale }).Clamp();

    /// <summary>Fits world points with padding; never zooms closer than the closest zoom.</summary>
    public static MapViewport Fit(IReadOnlyCollection<MapPoint> points, double width, double height, double padding) =>
        Fit(points, width, height, new MapRect(padding, padding, width - 2 * padding, height - 2 * padding));

    /// <summary>Fits world points inside <paramref name="area"/>, for example clear of map overlays.</summary>
    public static MapViewport Fit(IReadOnlyCollection<MapPoint> points, double width, double height, MapRect area)
    {
        if (points.Count == 0) return World(width, height);
        var left = points.Min(point => point.X);
        var right = points.Max(point => point.X);
        var top = points.Min(point => point.Y);
        var bottom = points.Max(point => point.Y);
        var centerY = (top + bottom) / 2;
        var usableWidth = Math.Max(1, area.Width);
        var usableHeight = Math.Max(1, area.Height);
        var scale = Math.Min(right - left < 1e-12 ? double.MaxValue : usableWidth / (right - left),
            bottom - top < 1e-12 ? double.MaxValue : usableHeight / (bottom - top));
        scale = Math.Clamp(scale, MinimumScale(width, height), Math.Max(MinimumScale(width, height), MaximumScaleAt(centerY, width)));
        var offsetX = area.Left + area.Width / 2 - width / 2;
        var offsetY = area.Top + area.Height / 2 - height / 2;
        return new MapViewport((left + right) / 2 - offsetX / scale, centerY - offsetY / scale, scale, width, height).Clamp();
    }

    /// <summary>A 1, 2 or 5 × 10ⁿ km bar no wider than <paramref name="maximumPixels"/>.</summary>
    public (double Km, double Pixels) ScaleBar(double maximumPixels)
    {
        var pixelsPerKm = PixelsPerKm;
        var limit = maximumPixels / pixelsPerKm;
        var magnitude = Math.Pow(10, Math.Floor(Math.Log10(limit)));
        var km = new[] { 5, 2, 1 }.Select(step => step * magnitude).First(value => value <= limit);
        return (km, km * pixelsPerKm);
    }
}

public readonly record struct CubicSegment(MapPoint Start, MapPoint Control1, MapPoint Control2, MapPoint End)
{
    public MapPoint At(double t)
    {
        var u = 1 - t;
        return Start * (u * u * u) + Control1 * (3 * u * u * t) + Control2 * (3 * u * t * t) + End * (t * t * t);
    }

    public IReadOnlyList<MapPoint> Sample(int count = 32)
    {
        var points = new MapPoint[count + 1];
        for (var index = 0; index <= count; index++) points[index] = At(index / (double)count);
        return points;
    }
}

public readonly record struct MapObstacle(MapPoint Center, double Clearance);

public static class RouteCurveBuilder
{
    public const double HandleCap = 0.4;
    public const double StopClearance = 14;
    public const double EmphasizedClearance = 21;
    private const double BundleDistance = 8;

    /// <summary>
    /// Builds links through every point. Smoothed handles follow the corner bisector, shrink on sharp turns and are
    /// capped at 40% of the shorter adjacent segment, so each segment progresses monotonically along its chord
    /// (no loops or overshoot). Segments that pass too close to an unrelated stop bend away from it, choosing the
    /// side with less bundling against links already drawn.
    /// </summary>
    public static IReadOnlyList<CubicSegment> Build(IReadOnlyList<MapPoint> points, bool smooth,
        IReadOnlyList<MapObstacle>? stops = null)
    {
        var segments = new List<CubicSegment>();
        if (points.Count < 2) return segments;
        var handles = new MapPoint[points.Count];
        if (smooth)
        {
            for (var index = 1; index < points.Count - 1; index++)
            {
                var incoming = points[index] - points[index - 1];
                var outgoing = points[index + 1] - points[index];
                if (incoming.Length < 1e-9 || outgoing.Length < 1e-9) continue;
                var bisector = incoming.Normalized + outgoing.Normalized;
                var straightness = bisector.Length / 2;
                handles[index] = bisector.Normalized * (HandleCap * straightness * Math.Min(incoming.Length, outgoing.Length));
            }
        }
        for (var index = 0; index < points.Count - 1; index++)
        {
            var start = points[index];
            var end = points[index + 1];
            var segment = new CubicSegment(start, start + handles[index], end - handles[index + 1], end);
            if (smooth && stops is not null)
                segment = AvoidStops(segment, stops, segments);
            segments.Add(segment);
        }
        return segments;
    }

    public static double Clearance(CubicSegment segment, MapObstacle stop) =>
        segment.Sample().Min(point => point.DistanceTo(stop.Center)) - stop.Clearance;

    private static CubicSegment AvoidStops(CubicSegment segment, IReadOnlyList<MapObstacle> stops, IReadOnlyList<CubicSegment> drawn)
    {
        var unrelated = stops.Where(stop => stop.Center.DistanceTo(segment.Start) > 0.5
            && stop.Center.DistanceTo(segment.End) > 0.5).ToArray();
        if (unrelated.Length == 0 || unrelated.All(stop => Clearance(segment, stop) >= 0)) return segment;

        var chord = segment.End - segment.Start;
        var normal = new MapPoint(-chord.Y, chord.X).Normalized;
        var limit = chord.Length * 1.5;
        var drawnSamples = drawn.SelectMany(link => link.Sample(16)).ToArray();
        CubicSegment? best = null;
        (int Bundling, double Offset) bestScore = (int.MaxValue, double.MaxValue);
        var fallback = segment;
        var fallbackClearance = double.MinValue;
        foreach (var side in new[] { 1.0, -1.0 })
        {
            for (var offset = 4.0; offset <= limit; offset += 4)
            {
                // Perpendicular control offsets keep chord progression monotonic, so the bend cannot loop.
                var shift = normal * (side * offset * 4 / 3);
                var candidate = segment with { Control1 = segment.Control1 + shift, Control2 = segment.Control2 + shift };
                var clearance = unrelated.Min(stop => Clearance(candidate, stop));
                if (clearance > fallbackClearance)
                {
                    fallbackClearance = clearance;
                    fallback = candidate;
                }
                if (clearance < 0) continue;
                var bundling = candidate.Sample(16).Count(point => drawnSamples.Any(other => other.DistanceTo(point) < BundleDistance));
                if ((bundling, offset).CompareTo(bestScore) < 0)
                {
                    best = candidate;
                    bestScore = (bundling, offset);
                }
                break;
            }
        }
        return best ?? fallback;
    }
}

public readonly record struct MapLabelRequest(MapPoint Marker, double MarkerRadius, double Width, double Height);

public readonly record struct MapLabelPlacement(MapRect Bounds, MapPoint LeaderStart, MapPoint LeaderEnd);

public static class MapLabelLayout
{
    private static readonly double[] Distances = [10, 22, 38, 58, 84, 120];
    private static readonly (double X, double Y)[] Directions =
        [(1, -1), (1, 1), (-1, -1), (-1, 1), (1, 0), (-1, 0), (0, -1), (0, 1)];

    /// <summary>
    /// Places each label in order without overlapping earlier labels, any marker or a reserved area (such as map
    /// controls), preferring nearby positions inside the map. Leaders run from the marker edge to the label's
    /// nearest point.
    /// </summary>
    public static IReadOnlyList<MapLabelPlacement> Place(IReadOnlyList<MapLabelRequest> requests, double width, double height,
        IReadOnlyList<MapRect>? reserved = null, double markerGap = 3)
    {
        var placed = new List<MapRect>();
        var result = new List<MapLabelPlacement>();
        foreach (var request in requests)
        {
            MapRect? chosen = null;
            var leastPenalty = double.MaxValue;
            foreach (var distance in Distances)
            {
                foreach (var (dx, dy) in Directions)
                {
                    var rect = Candidate(request, dx, dy, distance);
                    var penalty = placed.Sum(other => rect.OverlapArea(other))
                        + requests.Sum(marker => rect.IntersectsCircle(marker.Marker, marker.MarkerRadius + markerGap) ? 10_000 : 0)
                        + (reserved?.Sum(area => rect.Intersects(area) ? 5_000 + rect.OverlapArea(area) : 0) ?? 0)
                        + Outside(rect, width, height) * 100;
                    if (penalty < leastPenalty)
                    {
                        leastPenalty = penalty;
                        chosen = rect;
                    }
                    if (penalty == 0) break;
                }
                if (leastPenalty == 0) break;
            }
            var bounds = chosen!.Value;
            placed.Add(bounds);
            var end = bounds.Nearest(request.Marker);
            var direction = (end - request.Marker).Normalized;
            result.Add(new(bounds, request.Marker + direction * request.MarkerRadius, end));
        }
        return result;
    }

    private static MapRect Candidate(MapLabelRequest request, double dx, double dy, double distance)
    {
        var reach = request.MarkerRadius + distance;
        var anchor = request.Marker + new MapPoint(dx, dy).Normalized * reach;
        var left = dx > 0 ? anchor.X : dx < 0 ? anchor.X - request.Width : anchor.X - request.Width / 2;
        var top = dy > 0 ? anchor.Y : dy < 0 ? anchor.Y - request.Height : anchor.Y - request.Height / 2;
        return new(left, top, request.Width, request.Height);
    }

    private static double Outside(MapRect rect, double width, double height) =>
        Math.Max(0, -rect.Left) + Math.Max(0, rect.Right - width) + Math.Max(0, -rect.Top) + Math.Max(0, rect.Bottom - height);
}
