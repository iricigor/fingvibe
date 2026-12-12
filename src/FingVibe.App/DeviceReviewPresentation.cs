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

    internal IReadOnlyList<OverviewUnlabeledPreview> LatestPreview { get; init; } = [];

    internal OverviewLanSummary ApplyToOverview(OverviewLanSummary lan) => lan with
    {
        Unlabeled = SeenInLastScan,
        UnlabeledPreview = LatestPreview,
        CanCelebrate = AllAccountedFor
    };

    internal static DeviceReviewSummary Create(OverviewLanSummary lan, DateTimeOffset now,
        IReadOnlySet<string> recognizedOnNetwork)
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
            if (!responded && (lan.RetainedHistory[row.IdentityKey].LastSeen is not { } lastSeen
                    || lastSeen > now || now - lastSeen > ReviewWindow))
                continue;

            count++;
            var identified = row.UsageIdentity is not null;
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

        var latestIds = latest.Select(row => row.IdentityKey).ToHashSet(StringComparer.Ordinal);
        return new(latest, earlier, recognized, count, accountedFor,
            lan.HasRecentCompleteScan && responders.Count > 0 && count == accountedFor)
        {
            LatestPreview = lan.UnlabeledPreview.Where(row => latestIds.Contains(row.Identity)).ToArray()
        };
    }
}
