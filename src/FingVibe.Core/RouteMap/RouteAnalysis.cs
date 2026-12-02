using System.Globalization;
using System.Net;

namespace FingVibe.Core.RouteMap;

public sealed record RouteHopAnalysis(
    RouteHop Hop,
    RouteAddressScope? Scope,
    RouteLocation? Location,
    RouteOperator? Operator,
    CdnProvider? Cdn,
    double? DistanceFromStartKm,
    double? MinimumPlausibleRoundtrip)
{
    public int Number => Hop.Number;

    public IPAddress? Responder => Hop.Responder;

    /// <summary>The location is physically impossible for the measured RTT, measured from the start.</summary>
    public bool IsSuspicious => MinimumPlausibleRoundtrip is { } floor && Hop.MinimumRoundtrip is { } measured
        && floor > measured + RouteAnalyzer.SuspiciousAllowanceMilliseconds;
}

public sealed record RouteAnalysis(RouteTraceResult Trace, IReadOnlyList<RouteHopAnalysis> Hops, int? StartHopNumber)
{
    public RouteHopAnalysis? Start => Hops.FirstOrDefault(hop => hop.Number == StartHopNumber);

    /// <summary>
    /// The origin's place name: the last located hop that is still within 50 km of the start, so a start in a city
    /// district is named like the start stop on the map (for example hops 3–5 · Prague).
    /// </summary>
    public string? OriginLabel
    {
        get
        {
            if (Start is not { Location: { } start } first) return null;
            var label = start.Label;
            foreach (var hop in Hops.Where(hop => hop.Number > first.Number && hop.Location is not null
                         && hop.Scope == RouteAddressScope.Public))
            {
                if (RouteAnalyzer.DistanceKm(start, hop.Location!) > RouteAnalyzer.OriginAreaKm) break;
                label = hop.Location!.Label;
            }
            return label;
        }
    }

    public RouteHopAnalysis? Destination => Trace.Outcome == RouteTraceOutcome.Reached
        ? Hops.LastOrDefault(hop => hop.Hop.IsReached) : null;

    public IReadOnlyList<RouteHopAnalysis> Suspicious => Hops.Where(hop => hop.IsSuspicious).ToArray();

    /// <summary>Hops drawn on the map, in hop order. Private, shared and unanswered hops are never mapped.</summary>
    public IReadOnlyList<RouteHopAnalysis> MappedHops(bool excludeSuspicious) => Hops
        .Where(hop => hop.Location is not null && hop.Scope == RouteAddressScope.Public
            && (!excludeSuspicious || !hop.IsSuspicious))
        .ToArray();
}

public static class RouteAnalyzer
{
    public const double SpeedOfLightKmPerMs = 299.79;
    public const double DistanceAllowanceKm = 200;
    public const double SuspiciousAllowanceMilliseconds = 5;
    public const double OriginAreaKm = 50;

    public static RouteAnalysis Analyze(RouteTraceResult trace, IRouteGeoLookup? lookup, CdnClassifier? cdn)
    {
        var located = trace.Hops.Select(hop =>
        {
            if (hop.Responder is not { } responder) return (hop, scope: (RouteAddressScope?)null, location: (RouteLocation?)null, op: (RouteOperator?)null);
            var scope = RouteAddressClassifier.Classify(responder);
            return scope == RouteAddressScope.Public
                ? (hop, scope, lookup?.Locate(responder), lookup?.FindOperator(responder))
                : (hop, scope, null, null);
        }).ToArray();

        // The route starts at the first responding public hop that can be located; with a VPN this is near its server.
        var start = located.FirstOrDefault(item => item.location is not null);
        var startLocation = start.location;
        var hops = located.Select(item =>
        {
            double? distance = startLocation is not null && item.location is not null
                ? DistanceKm(startLocation, item.location) : null;
            return new RouteHopAnalysis(item.hop, item.scope, item.location, item.op,
                item.hop.Responder is { } address && item.scope == RouteAddressScope.Public ? cdn?.Classify(address, item.op) : null,
                distance, distance is { } km ? MinimumPlausibleRoundtrip(km) : null);
        }).ToArray();
        return new(trace, hops, startLocation is null ? null : start.hop.Number);
    }

    /// <summary>A lenient light-speed floor: 2 × max(0, distance − 200 km) ÷ 299.79 km/ms.</summary>
    public static double MinimumPlausibleRoundtrip(double distanceKm) =>
        2 * Math.Max(0, distanceKm - DistanceAllowanceKm) / SpeedOfLightKmPerMs;

    public static double DistanceKm(RouteLocation from, RouteLocation to) =>
        DistanceKm(from.Latitude, from.Longitude, to.Latitude, to.Longitude);

    public static double DistanceKm(double latitude1, double longitude1, double latitude2, double longitude2)
    {
        const double radiusKm = 6371.0088;
        static double Radians(double degrees) => degrees * Math.PI / 180;
        var dLat = Radians(latitude2 - latitude1);
        var dLon = Radians(longitude2 - longitude1);
        var a = Math.Pow(Math.Sin(dLat / 2), 2)
            + Math.Cos(Radians(latitude1)) * Math.Cos(Radians(latitude2)) * Math.Pow(Math.Sin(dLon / 2), 2);
        return 2 * radiusKm * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }

    /// <summary>Formats hop numbers as ranges, for example 3–5, 10.</summary>
    public static string FormatHopRanges(IEnumerable<int> numbers)
    {
        var sorted = numbers.Distinct().Order().ToArray();
        var parts = new List<string>();
        for (var index = 0; index < sorted.Length;)
        {
            var end = index;
            while (end + 1 < sorted.Length && sorted[end + 1] == sorted[end] + 1) end++;
            parts.Add(end == index
                ? sorted[index].ToString(CultureInfo.InvariantCulture)
                : $"{sorted[index].ToString(CultureInfo.InvariantCulture)}–{sorted[end].ToString(CultureInfo.InvariantCulture)}");
            index = end + 1;
        }
        return string.Join(", ", parts);
    }

    public static string FormatRoundtripRange(RouteHop hop)
    {
        if (hop.MinimumRoundtrip is not { } min || hop.MaximumRoundtrip is not { } max) return "* * *";
        static string Value(double ms) => ms < 1 ? "<1" : Math.Round(ms).ToString("0", CultureInfo.CurrentCulture);
        var range = Value(min) == Value(max) ? $"{Value(min)} ms" : $"{Value(min)}–{Value(max)} ms";
        return hop.Timeouts > 0 ? range + " *" : range;
    }
}

public enum RouteStopRole { Intermediate, Start, Destination, StartAndDestination }

public enum RouteLinkStyle { Solid, Gap, Suspicious }

/// <summary>One drawn marker: hops whose markers would overlap at the current zoom share a stop.</summary>
public sealed record RouteStop(IReadOnlyList<RouteHopAnalysis> Hops, MapPoint Position, RouteStopRole Role)
{
    public string HopRanges => RouteAnalyzer.FormatHopRanges(Hops.Select(hop => hop.Number));

    public string City => Hops[^1].Location!.Label;

    public CdnProvider? Cdn => Hops.Select(hop => hop.Cdn).LastOrDefault(provider => provider is not null);

    public bool IsSuspicious => Hops.All(hop => hop.IsSuspicious);

    public bool IsEmphasized => Role != RouteStopRole.Intermediate;

    public string RoleText => Role switch
    {
        RouteStopRole.Start => "Start",
        RouteStopRole.Destination => "Destination",
        RouteStopRole.StartAndDestination => "Start and destination",
        _ => string.Empty
    };

    public string HopsText => (Hops.Count == 1 ? "hop " : "hops ") + HopRanges;

    /// <summary>For example "3–5 · Prague" or "Prague · Start · hops 3–5".</summary>
    public string Label => IsEmphasized ? $"{City} · {RoleText} · {HopsText}" : $"{HopRanges} · {City}";
}

public sealed record RouteLink(int From, int To, RouteLinkStyle Style);

public sealed record RouteDrawing(IReadOnlyList<RouteStop> Stops, IReadOnlyList<int> Path, IReadOnlyList<RouteLink> Links);

public static class RouteStopLayout
{
    /// <summary>
    /// Groups mapped hops whose screen markers overlap, orders the visited stops by hop number and styles links:
    /// dashed across unknown, unanswered or excluded hops, amber when either end is a suspicious location.
    /// </summary>
    public static RouteDrawing Build(RouteAnalysis analysis, bool excludeSuspicious, Func<RouteLocation, MapPoint> toScreen,
        double overlapDistance)
    {
        var mapped = analysis.MappedHops(excludeSuspicious);
        var points = mapped.Select(hop => toScreen(hop.Location!)).ToArray();
        var parent = Enumerable.Range(0, mapped.Count).ToArray();
        int Root(int index) => parent[index] == index ? index : parent[index] = Root(parent[index]);
        for (var first = 0; first < mapped.Count; first++)
            for (var second = first + 1; second < mapped.Count; second++)
                if (points[first].DistanceTo(points[second]) < overlapDistance)
                    parent[Root(second)] = Root(first);

        var groups = Enumerable.Range(0, mapped.Count).GroupBy(Root).OrderBy(group => group.Min()).ToArray();
        var stopOf = new int[mapped.Count];
        var startNumber = analysis.StartHopNumber;
        var destinationNumber = analysis.Destination is { } destination && mapped.Contains(destination) ? destination.Number : (int?)null;
        var stops = groups.Select((group, stopIndex) =>
        {
            foreach (var member in group) stopOf[member] = stopIndex;
            var hops = group.Select(index => mapped[index]).ToArray();
            var anchor = group.Min();
            var hasStart = hops.Any(hop => hop.Number == startNumber);
            var hasDestination = hops.Any(hop => hop.Number == destinationNumber);
            var role = hasStart && hasDestination ? RouteStopRole.StartAndDestination
                : hasStart ? RouteStopRole.Start : hasDestination ? RouteStopRole.Destination : RouteStopRole.Intermediate;
            // Emphasized stops stay at their own hop's location; other merged stops use their first hop's location.
            var position = role is RouteStopRole.Start or RouteStopRole.StartAndDestination
                ? points[Array.FindIndex(mapped.ToArray(), hop => hop.Number == startNumber)]
                : role == RouteStopRole.Destination
                    ? points[Array.FindIndex(mapped.ToArray(), hop => hop.Number == destinationNumber)]
                    : points[anchor];
            return new RouteStop(hops, position, role);
        }).ToArray();

        var path = new List<int>();
        var links = new List<RouteLink>();
        for (var index = 0; index < mapped.Count; index++)
        {
            var stop = stopOf[index];
            if (path.Count > 0 && path[^1] == stop) continue;
            if (path.Count > 0)
            {
                var previousHop = mapped[index - 1];
                var gap = mapped[index].Number - previousHop.Number > 1;
                var suspicious = !excludeSuspicious && (mapped[index].IsSuspicious || previousHop.IsSuspicious);
                links.Add(new(path[^1], stop, suspicious ? RouteLinkStyle.Suspicious : gap ? RouteLinkStyle.Gap : RouteLinkStyle.Solid));
            }
            path.Add(stop);
        }
        return new(stops, path, links);
    }
}
