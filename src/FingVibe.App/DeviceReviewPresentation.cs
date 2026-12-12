namespace FingVibe.App;

internal sealed record DeviceReviewSummary(
    IReadOnlyList<ScanResultRow> SeenInLastScan,
    IReadOnlyList<ScanResultRow> SeenEarlier,
    IReadOnlyList<ScanResultRow> RecognizedUnassigned,
    int TotalCount,
    int AccountedForCount,
    bool AllAccountedFor)
{
    private static readonly TimeSpan ReviewWindow = TimeSpan.FromDays(30);

    internal static DeviceReviewSummary Create(OverviewLanSummary lan, string networkId, string subnet,
        DateTimeOffset now, IReadOnlySet<string> recognizedOnNetwork)
    {
        var responders = lan.ApplicableScanTime is { } scanTime && scanTime <= now && now - scanTime <= ReviewWindow
            ? lan.Responders.Select(row => row.IdentityKey).ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);
        var latest = new List<ScanResultRow>();
        var earlier = new List<ScanResultRow>();
        var recognized = new List<ScanResultRow>();
        var count = 0;
        var accountedFor = 0;
        foreach (var row in lan.Retained)
        {
            var responded = responders.Contains(row.IdentityKey);
            if (!responded && (row.GetHistorySummary(networkId, subnet).LastSeen is not { } lastSeen
                    || lastSeen > now || now - lastSeen > ReviewWindow))
                continue;

            count++;
            var identified = row.MacAddress is not null || row.LinkedDevice is not null || row.VirtualDevice is not null;
            if (identified && (row.PersonId is not null || row.RoomId is not null))
                accountedFor++;
            else if (identified && recognizedOnNetwork.Contains(row.IdentityKey))
            {
                accountedFor++;
                recognized.Add(row);
            }
            else if (responded)
                latest.Add(row);
            else
                earlier.Add(row);
        }

        return new(latest, earlier, recognized, count, accountedFor,
            lan.HasRecentCompleteScan && responders.Count > 0 && count == accountedFor);
    }
}
