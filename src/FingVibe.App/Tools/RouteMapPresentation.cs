using System.Globalization;
using FingVibe.Core.RouteMap;

namespace FingVibe.App;

internal sealed record RouteHopRow(int Number, string AddressText, string PlaceText, string? CdnTag, string RoundtripText,
    bool IsAnswered, bool IsFlagged, string AccessibleText);

/// <summary>One autocomplete suggestion; the first row of each group carries its heading.</summary>
internal sealed record RouteSuggestionRow(string Hostname, string Name, string Detail, string? GroupHeader, string? GroupNote,
    string AccessibleText)
{
    // The suggestion list names its items with ToString, so screen readers hear the whole suggestion.
    public override string ToString() => AccessibleText;
}

/// <summary>Text for the Route map page; the hop list conveys everything the map shows.</summary>
internal static class RouteMapPresentation
{
    public static string Title(RouteAnalysis analysis) =>
        $"{analysis.OriginLabel ?? "This PC"} → {analysis.Trace.Destination}";

    public static string Status(RouteTraceResult trace)
    {
        var hops = trace.Hops.Count;
        var hopText = hops == 1 ? "1 hop" : $"{hops} hops";
        return trace.Outcome switch
        {
            RouteTraceOutcome.Reached => trace.Hops[^1].MinimumRoundtrip is { } rtt
                ? $"Reached · {hopText} · {Milliseconds(rtt)}" : $"Reached · {hopText}",
            RouteTraceOutcome.Cancelled => $"Cancelled · {hopText} measured",
            _ => $"Not reached · {hopText}"
        };
    }

    public static string TracedAddress(RouteTraceResult trace) =>
        trace.Destination == trace.TracedAddress.ToString()
            ? $"Traced IPv4: {trace.TracedAddress}"
            : $"Traced IPv4: {trace.TracedAddress}, resolved once from {trace.Destination}. Locations use this exact address.";

    public static RouteHopRow Row(RouteHopAnalysis hop, bool excludeSuspicious)
    {
        var responders = hop.Hop.Responders;
        var address = responders.Count switch
        {
            0 => "No response",
            1 => responders[0].ToString(),
            _ => $"{responders[0]} (+{responders.Count - 1} more)"
        };
        var place = hop.Scope switch
        {
            null => string.Empty,
            RouteAddressScope.Private => "private",
            RouteAddressScope.SharedCgnat => "shared CGNAT",
            RouteAddressScope.Special => "special-purpose",
            _ when hop.Location is null => "location unknown",
            _ when hop.IsSuspicious => $"{hop.Location.Label} · {(excludeSuspicious ? "excluded" : "suspicious")}",
            _ => hop.Location.Label
        };
        var cdn = hop.Cdn is { } provider ? $"CDN · {provider.ShortName}" : null;
        var roundtrip = RouteAnalyzer.FormatRoundtripRange(hop.Hop);
        var spoken = new List<string> { $"Hop {hop.Number}" };
        spoken.Add(responders.Count == 0 ? "no response" : string.Join(", ", responders));
        if (place.Length > 0) spoken.Add(place.Replace(" · ", ", ", StringComparison.Ordinal));
        if (hop.IsSuspicious)
            spoken.Add($"location is suspicious: needs at least {Milliseconds(hop.MinimumPlausibleRoundtrip!.Value)}");
        if (cdn is not null) spoken.Add($"content delivery network, {hop.Cdn!.Name}");
        if (hop.Hop.MinimumRoundtrip is not null)
            spoken.Add($"round trip {roundtrip.TrimEnd('*', ' ')}");
        if (hop.Hop.Timeouts > 0)
            spoken.Add($"{hop.Hop.Timeouts} of {hop.Hop.Probes.Count} probes timed out");
        return new(hop.Number, address, place, cdn, roundtrip, responders.Count > 0, hop.IsSuspicious, string.Join(", ", spoken));
    }

    /// <summary>Explains unanswered hops followed by later replies; returns null when there are none.</summary>
    public static string? SilentHopsNote(RouteTraceResult trace)
    {
        var lastAnswered = trace.Hops.LastOrDefault(hop => hop.Responder is not null)?.Number ?? 0;
        var silent = trace.Hops.Where(hop => hop.Responder is null && hop.Number < lastAnswered).Select(hop => hop.Number).ToArray();
        if (silent.Length == 0) return null;
        var hops = RouteAnalyzer.FormatHopRanges(silent);
        var noun = silent.Length == 1 ? "Hop" : "Hops";
        var verb = trace.Outcome == RouteTraceOutcome.Reached ? "later hops and the destination did" : "later hops did";
        return $"{noun} {hops} did not answer; {verb}. Missing replies are not a broken path: many routers don't answer these probes.";
    }

    public static string? SuspiciousTitle(RouteAnalysis analysis, bool excluded)
    {
        var count = analysis.Suspicious.Count;
        if (count == 0) return null;
        var noun = count == 1 ? "1 suspicious location" : $"{count} suspicious locations";
        return excluded ? $"{noun} excluded from the map" : $"{noun} shown with amber dashed links";
    }

    public static IReadOnlyList<string> SuspiciousDetails(RouteAnalysis analysis, bool excluded)
    {
        if (analysis.Suspicious.Count == 0) return [];
        var lines = analysis.Suspicious.Select(hop =>
            $"Hop {hop.Number} · {hop.Location!.Label} estimate · measured RTT {Milliseconds(hop.Hop.MinimumRoundtrip!.Value)} · light-speed minimum {Milliseconds(hop.MinimumPlausibleRoundtrip!.Value)}")
            .ToList();
        lines.Add($"Measured from the start in {analysis.OriginLabel}, allowing {RouteAnalyzer.DistanceAllowanceKm:0} km and {RouteAnalyzer.SuspiciousAllowanceMilliseconds:0} ms.");
        lines.Add(excluded
            ? "Excluded hops stay in the list; a dashed link spans the gap."
            : "Turn on Exclude suspicious hops to remove these locations from the map.");
        lines.Add("Heuristic only: locations that aren't flagged are not verified.");
        return lines;
    }

    /// <summary>Explains a destination answered by a CDN copy; returns null otherwise.</summary>
    public static string? CdnExplanation(RouteAnalysis analysis)
    {
        if (analysis.Destination is not { Cdn: { } cdn } destination) return null;
        var distance = destination.Hop.MinimumRoundtrip is { } rtt ? $", {Milliseconds(rtt)} away" : string.Empty;
        var place = destination.Location is { } location ? $" in {location.Label}" : string.Empty;
        return $"{analysis.Trace.Destination} answered from {cdn.Name}, a content delivery network (CDN){distance}{place}. "
            + "CDNs keep copies of large websites close to visitors, so this route ends at the nearest copy, not at the site's own servers.";
    }

    public static string DatabaseStatus(DbIpDatabaseInfo city, DbIpDatabaseInfo asn, DateTimeOffset now, bool refreshWaitsForUnmetered)
    {
        if (!city.Installed && !asn.Installed) return "Location databases aren't downloaded yet.";
        var parts = new List<string>();
        var built = new[] { city.BuildDate, asn.BuildDate }.Where(date => date is not null).Max();
        if (built is { } month) parts.Add($"{month.ToString("MMMM yyyy", CultureInfo.CurrentCulture)} Lite databases (City, ASN)");
        var oldest = new[] { city.Age(now), asn.Age(now) }.Where(age => age is not null).Max();
        if (oldest is { } age) parts.Add(Age(age));
        foreach (var info in new[] { city, asn }.Where(info => !info.Installed))
            parts.Add($"{Name(info.Kind)} database missing");
        foreach (var info in new[] { city, asn }.Where(info => info.LastError is not null))
            parts.Add($"{Name(info.Kind)} update failed: {info.LastError}");
        if (refreshWaitsForUnmetered && (city.IsDue(now) || asn.IsDue(now)))
            parts.Add("automatic refresh waits for an unmetered connection");
        return string.Join(" · ", parts);
    }

    public static string Age(TimeSpan age) => age.TotalDays < 1 ? "downloaded today"
        : age.TotalDays < 2 ? "downloaded yesterday"
        : $"downloaded {Math.Floor(age.TotalDays).ToString("0", CultureInfo.CurrentCulture)} days ago";

    public static string Milliseconds(double value) =>
        value < 1 ? "<1 ms" : $"{Math.Round(value).ToString("0", CultureInfo.CurrentCulture)} ms";

    public static IReadOnlyList<RouteSuggestionRow> SuggestionRows(IReadOnlyList<RouteDestinationMatch> matches)
    {
        var rows = new List<RouteSuggestionRow>(matches.Count);
        string? previous = null;
        foreach (var match in matches)
        {
            var entry = match.Entry;
            var first = match.GroupName != previous;
            previous = match.GroupName;
            var company = match.CountryCode is null;
            var valueDate = company && DateOnly.TryParseExact(entry.MarketValueDate, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var parsed) ? parsed : (DateOnly?)null;
            var detail = company
                ? $"{MarketValue(entry.MarketValueUsd, spoken: false)} · {valueDate?.ToString("MMM yyyy", CultureInfo.CurrentCulture)}"
                : entry.City ?? string.Empty;
            var note = !first ? null : company ? "By market value on the date shown · Wikidata"
                : $"Representative destinations · located in {match.GroupName}";
            var spoken = company
                ? $"{entry.Hostname}, {entry.Name}, number {entry.Rank} of the {RouteDestinationCatalog.CompaniesGroupName.ToLowerInvariant()}, "
                  + $"market value {MarketValue(entry.MarketValueUsd, spoken: true)} on {valueDate?.ToString("d MMMM yyyy", CultureInfo.CurrentCulture)}"
                : $"{entry.Hostname}, {entry.Name}, {entry.City}, {match.GroupName}";
            rows.Add(new(entry.Hostname, entry.Name, detail, first ? match.GroupName : null, note, spoken));
        }
        return rows;
    }

    public static string MarketValue(long? usd, bool spoken)
    {
        if (usd is not { } value) return string.Empty;
        var (amount, shortUnit, longUnit) = value >= 1_000_000_000_000 ? (value / 1e12, "T", "trillion")
            : value >= 1_000_000_000 ? (value / 1e9, "B", "billion") : (value / 1e6, "M", "million");
        var number = amount.ToString(amount >= 100 ? "0" : "0.#", CultureInfo.CurrentCulture);
        return spoken ? $"{number} {longUnit} US dollars" : $"${number}{shortUnit}";
    }

    private static string Name(DbIpDatabaseKind kind) => kind == DbIpDatabaseKind.City ? "City" : "ASN";
}
