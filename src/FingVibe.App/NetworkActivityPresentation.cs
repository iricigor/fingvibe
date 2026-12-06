using System.Globalization;
using FingVibe.Core.Models;

namespace FingVibe.App;

public sealed record NetworkActivityDisplay(
    ActivityBuckets Buckets, IReadOnlyList<DeviceActivityCell> Cells, string Legend,
    int Contributors, int UnavailableContributors, int EvidenceCells, decimal? Maximum)
{
    public decimal? Minimum { get; init; }
    public IReadOnlyList<DeviceActivityCell> AverageCells { get; init; } = [];
}

public enum ActivityCompareMode { SameClock, SameDay }

public sealed record ActivityComparison(decimal Delta, decimal Baseline, string Description);

public static class ActivityComparer
{
    // Result is aligned with averageCells followed by cells; null where no numeric comparison exists.
    public static IReadOnlyList<ActivityComparison?> Compare(IReadOnlyList<DeviceActivityCell> averageCells,
        IReadOnlyList<DeviceActivityCell> cells, ActivityCompareMode mode)
    {
        var columns = averageCells.Count;
        var result = new ActivityComparison?[columns + cells.Count];
        if (columns == 0 || cells.Count % columns != 0) return result;
        var known = averageCells.Where(cell => cell.Measure is not null).Select(cell => cell.Measure!.Value).ToArray();
        var overall = known.Length == 0 ? (decimal?)null : known.Average();
        for (var column = 0; column < columns; column++)
            if (averageCells[column].Measure is { } value && overall is { } whole)
                result[column] = Make(value, whole, "the whole-day average of the available averages");
        for (var index = 0; index < cells.Count; index++)
        {
            if (cells[index].Measure is not { } value) continue;
            decimal? baseline;
            string source;
            if (mode == ActivityCompareMode.SameClock)
            {
                baseline = averageCells[index % columns].Measure;
                source = $"the Available avg. at {DeviceActivityPresentation.Interval(averageCells[index % columns].StartHour, averageCells[index % columns].Hours)}";
            }
            else
            {
                var row = cells.Skip(index / columns * columns).Take(columns).Where(cell => cell.Measure is not null)
                    .Select(cell => cell.Measure!.Value).ToArray();
                baseline = row.Length == 0 ? null : row.Average();
                source = $"the average of {cells[index].RowLabel}";
            }
            if (baseline is { } b) result[columns + index] = Make(value, b, source);
        }
        return result;
    }

    public static string FormatDelta(decimal delta) =>
        (delta > 0 ? "+" : delta < 0 ? "\u2212" : "") + Math.Abs(delta).ToString("0.#", CultureInfo.CurrentCulture);

    private static ActivityComparison Make(decimal value, decimal baseline, string source) =>
        new(value - baseline, baseline, $"{FormatDelta(value - baseline)} compared with {source} ({baseline.ToString("0.#", CultureInfo.CurrentCulture)}).");
}

public static class NetworkActivityPresentation
{
    public static IReadOnlyList<ActivityContributor> Contributors(DeviceInventoryData data,
        AnalyticsEvidence evidence, CancellationToken cancellationToken = default)
    {
        if (data.Revision != evidence.Revision)
            throw new InvalidOperationException("Current metadata and activity evidence have different saved revisions.");
        var categories = DeviceUsageClassifier.Classify(
            evidence with { FirstDate = evidence.LastDate.AddDays(-6) }, cancellationToken);
        var slots = data.VirtualDevices.ToDictionary(slot => LogicalDeviceId.Virtual(slot.Id));
        var linked = data.LinkedDevices.ToDictionary(device => LogicalDeviceId.Linked(device.Id));
        var result = new ActivityContributor[evidence.Devices.Count];
        for (var index = 0; index < result.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var id = evidence.Devices[index].Identity;
            ScanResultRow row;
            Guid? room;
            Guid? person;
            if (id.Kind == "linked")
            {
                var device = linked[id];
                row = ScanResultRow.ForLinkedDevice(device, data);
                room = device.Assignment?.RoomId;
                person = device.Assignment?.PersonId;
            }
            else if (id.Kind == "virtual")
            {
                var slot = slots[id];
                row = new(slot, data, 0);
                room = slot.Assignment?.RoomId;
                person = slot.Assignment?.PersonId;
            }
            else
            {
                row = ScanResultRow.ForDevice(data.Devices[id.Id], data);
                room = data.GetAssignment(id.Id)?.RoomId;
                person = data.GetAssignment(id.Id)?.PersonId;
            }
            result[index] = new(id, room, row.Type,
                DeviceUsageClassifier.Resolve(data.GetUsageCategoryOverride(id), person, categories[id].Category));
        }
        return Array.AsReadOnly(result);
    }

    public static NetworkActivityDisplay Create(AnalyticsEvidence evidence, DeviceInventoryData data,
        int hours, bool weekdays, ActivityCountFilter filter, CancellationToken cancellationToken = default)
        => Create(evidence, Contributors(data, evidence, cancellationToken), hours, weekdays, filter, cancellationToken);

    public static NetworkActivityDisplay Create(AnalyticsEvidence evidence, IReadOnlyList<ActivityContributor> contributors,
        int hours, bool weekdays, ActivityCountFilter filter, CancellationToken cancellationToken = default,
        bool networkStyle = true)
    {
        var buckets = DeviceActivity.Group(evidence, hours, cancellationToken);
        var days = NetworkActivity.Count(buckets, contributors, filter, cancellationToken);
        var weekly = weekdays ? NetworkActivity.ByWeekday(days, cancellationToken) : [];
        var averages = networkStyle ? days.GroupBy(day => day.StartHour).OrderBy(group => group.Key).Select(group =>
        {
            var applicable = group.Where(day => day.IsApplicable).ToArray();
            var numeric = applicable.Where(day => day.Coverage != AnalyticsCoverage.Unknown).ToArray();
            var sum = numeric.Sum(day => (long)day.Count);
            var partial = numeric.Count(day => day.Coverage == AnalyticsCoverage.Partial);
            var mean = numeric.Length == 0 ? (decimal?)null : (decimal)sum / numeric.Length;
            var details = $"Available average {DeviceActivityPresentation.Interval(group.Key, hours)}: " +
                (mean is null ? "No scan evidence - no available daily counts. "
                    : $"Average {(partial > 0 ? "at least " : "")}{Format(mean.Value)} observed devices; " +
                        $"sum {sum} / {numeric.Length} observed dates; {partial} partial dates included. ") +
                $"{applicable.Length - numeric.Length} dates without numeric evidence excluded; " +
                $"{group.Count() - applicable.Length} not applicable (skipped DST hour).";
            return (Hour: group.Key, Applicable: applicable.Length > 0, Mean: mean, Partial: partial > 0, Details: details);
        }).ToArray() : [];
        var observed = weekdays ? weekly.Where(day => day.ApplicableDates > 0)
            .Select(day => networkStyle ? day.ObservedMean : day.Mean) : days
            .Where(day => day.IsApplicable && day.Coverage != AnalyticsCoverage.Unknown)
            .Select(day => (decimal?)day.Count);
        var values = observed.Concat(averages.Select(average => average.Mean)).Where(value => value is not null).ToArray();
        var minimum = networkStyle ? values.DefaultIfEmpty().Min() : values.Length > 0 ? 0m : (decimal?)null;
        var maximum = values.DefaultIfEmpty().Max();
        var zone = TimeZoneInfo.FindSystemTimeZoneById(buckets.TimeZoneId);
        var cells = weekdays ? weekly.Select(day =>
        {
            var mean = networkStyle ? day.ObservedMean : day.Mean;
            var known = mean is not null;
            var detail = $"{day.Day} {DeviceActivityPresentation.Interval(day.StartHour, day.Hours)}: " +
                (day.Mean is not null ? $"Average {Format(day.Mean.Value)} devices; exact sum {day.Numerator} / {day.ExactDates} exact dates. " +
                    $"Exact daily counts: {string.Join(", ", day.ExactDailyCounts)}. "
                    : "Unavailable - no exact daily counts. ") +
                $"{day.ExactDates} / {day.ApplicableDates} applicable dates observed; " +
                $"{day.PartialDates} partial dates excluded; {day.UnknownDates} unknown dates excluded; " +
                $"{day.IncludedDates - day.ApplicableDates} not applicable (skipped DST hour)." +
                (day.CurrentDates > 0 ? " Today is partial; only evidence collected so far is included." : "");
            if (networkStyle)
            {
                detail = $"{day.Day} {DeviceActivityPresentation.Interval(day.StartHour, day.Hours)}: " +
                    (known ? day.PartialDates > 0
                        ? $"Average at least {Format(mean!.Value)} observed devices; includes incomplete lower-bound counts. "
                        : $"Average {Format(mean!.Value)} observed devices. "
                        : "No scan evidence - no available daily counts. ") +
                    (known ? $"Sum {day.ObservedNumerator} / {day.ObservedDailyCounts.Count} observed dates. " +
                        $"Observed daily counts: {string.Join(", ", day.ObservedDailyCounts)}. " : "") +
                    $"{day.ObservedDailyCounts.Count} / {day.ApplicableDates} applicable dates observed; " +
                    $"{day.ExactDates} exact dates; {day.PartialDates} partial dates included; " +
                    $"{day.UnknownDates} unknown dates excluded; " +
                    $"{day.IncludedDates - day.ApplicableDates} not applicable (skipped DST hour)." +
                    (day.CurrentDates > 0 ? " Today contains only evidence collected so far." : "");
            }
            return Cell(day.Day.ToString()[..3], $"{day.IncludedDates} days", day.StartHour, day.Hours,
                day.ApplicableDates > 0, mean, minimum, maximum, day.PartialDates + day.UnknownDates > 0,
                day.ApplicableDates == 0 ? "-" : known ? Format(mean!.Value) : "", detail, networkStyle);
        }).ToArray() : days.Select(day =>
        {
            var known = day.Coverage != AnalyticsCoverage.Unknown;
            var lowerBound = day.Coverage == AnalyticsCoverage.Partial;
            var future = networkStyle && IsFuture(day, buckets.QueryTime, zone);
            var description = !day.IsApplicable ? "Not applicable - skipped DST hour."
                : future ? "Future interval - has not occurred yet."
                : !known ? networkStyle ? "No scan evidence - count unavailable." : "Unknown - no eligible scan evidence."
                : lowerBound ? networkStyle ? $"At least {day.Count} devices; incomplete evidence, included in observed weekday averages."
                    : $"At least {day.Count} devices; incomplete evidence, excluded from exact weekday averages."
                : $"{day.Count} distinct devices; exact daily count.";
            var detail = $"{day.Date:ddd d MMM yyyy} {DeviceActivityPresentation.Interval(day.StartHour, day.Hours)}: " +
                $"{description} {day.CompletedScans} completed ledger scans; {day.LegacySamples} explicit legacy samples." +
                (day.IsPartialDate && !future ? networkStyle ? " Today contains only evidence collected so far."
                    : " Today is partial; later hours are unknown." : "");
            return Cell(day.Date.ToString("ddd d MMM", CultureInfo.CurrentCulture), "", day.StartHour, day.Hours,
                day.IsApplicable, known ? day.Count : null, minimum, maximum, lowerBound || !known,
                !day.IsApplicable ? "-" : !known ? "" : lowerBound && !networkStyle ? $"{day.Count}+"
                    : day.Count.ToString(CultureInfo.CurrentCulture), detail, networkStyle)
                with { IsFuture = future };
        }).ToArray();
        var selected = contributors.Select((device, index) => (device, index)).Where(item => filter.Matches(item.device)).ToArray();
        var unavailable = selected.Count(item => evidence.Devices[item.index].FirstReliableSighting is null
            || evidence.Devices[item.index].AmbiguousMapping);
        var unit = weekdays ? networkStyle ? "Average observed devices" : "Average devices" : "Distinct devices";
        var legend = maximum is null ? weekdays ? $"{unit}: unavailable (no observed weekday values)."
                : $"{unit}: unavailable (no numeric scan evidence)."
            : !weekdays && maximum == 0 && days.All(day => day.Coverage != AnalyticsCoverage.Exact)
                ? $"{unit}: lower bound 0 only; exact counts unavailable." : maximum == 0
            ? $"{unit}: 0 only; no positive range."
            : minimum == maximum ? $"{unit}: {Format(maximum.Value)} only; one green shade."
            : $"{unit}: {Format(minimum!.Value)} to {Format(maximum.Value)}; light to strong green.";
        var help = " Blank: no scan evidence. \u00B7: future. 0: observed zero (may be a lower bound). -: not applicable. Some counts are lower bounds; focus/select for At least N and coverage. Weekday averages include available exact and partial counts; missing dates are excluded, not zero.";
        if (!networkStyle)
        {
            legend = maximum is null ? $"{unit}: unavailable (no exact values)."
                : !weekdays && maximum == 0 && days.All(day => day.Coverage != AnalyticsCoverage.Exact)
                    ? $"{unit}: lower bound 0+ only; exact counts unavailable." : maximum == 0
                    ? $"{unit}: 0 only; no positive range."
                    : $"{unit}: 0 (quiet grey) to {Format(maximum.Value)} (strongest green).";
            help = " ?: count unavailable. Small trailing ?: unknown/partial dates excluded. N+: at least N, not an exact count. -: not applicable.";
        }
        return new(buckets, cells, legend + help,
            selected.Length, unavailable, days.Count(day => day.Coverage != AnalyticsCoverage.Unknown), maximum)
            {
                Minimum = networkStyle ? minimum : null,
                AverageCells = averages.Select(average => Cell("Available avg.", "", average.Hour, hours,
                    average.Applicable, average.Mean, minimum, maximum, average.Partial,
                    !average.Applicable ? "-" : average.Mean is { } mean ? Format(mean) : "",
                    average.Details, networkStyle)).ToArray()
            };
    }

    private static DeviceActivityCell Cell(string row, string total, int hour, int hours, bool applicable,
        decimal? count, decimal? minimum, decimal? maximum, bool hatched, string value, string details, bool networkStyle) =>
        new(row, total, hour, hours, applicable,
            count is null ? AnalyticsResponse.Unknown : count == 0 ? AnalyticsResponse.DidNotRespond : AnalyticsResponse.Responded,
            count is null ? null : maximum > minimum ? (count - minimum) / (maximum - minimum) : count > 0 ? .5m : 0m,
            applicable && hatched, value, details) { IsNetworkCount = networkStyle, Measure = applicable ? count : null };

    public static IReadOnlyList<decimal> LegendValues(decimal minimum, decimal maximum) =>
        minimum == maximum ? [minimum] : [minimum, minimum + (maximum - minimum) * .25m,
            minimum + (maximum - minimum) * .5m, minimum + (maximum - minimum) * .75m, maximum];

    private static bool IsFuture(ActivityCountDay day, DateTimeOffset now, TimeZoneInfo zone)
    {
        if (!day.IsApplicable) return false;
        var start = day.Date.ToDateTime(new TimeOnly(day.StartHour, 0), DateTimeKind.Unspecified);
        while (zone.IsInvalidTime(start)) start = start.AddMinutes(1);
        // A repeated hour has already begun when its first occurrence starts.
        var offset = zone.IsAmbiguousTime(start) ? zone.GetAmbiguousTimeOffsets(start).Max() : zone.GetUtcOffset(start);
        return new DateTimeOffset(start, offset) > now;
    }

    private static string Format(decimal value) => value.ToString("0.#", CultureInfo.CurrentCulture);
}
