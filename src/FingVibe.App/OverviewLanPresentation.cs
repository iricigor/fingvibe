using FingVibe.Core.Models;

namespace FingVibe.App;

internal sealed record OverviewLanSummary(
    IReadOnlyList<ScanResultRow> Retained, IReadOnlyList<ScanResultRow> Responders,
    IReadOnlyList<ScanResultRow> Unlabeled, bool CanCelebrate, string? Unavailable)
{
    internal int RetainedOnline { get; init; }
    internal int RetainedOffline { get; init; }
    internal int RetainedUnknown => Retained.Count - RetainedOnline - RetainedOffline;
    internal IReadOnlyList<OverviewUnlabeledPreview> UnlabeledPreview { get; init; } = [];
    internal static OverviewLanSummary Create(IEnumerable<ScanResultRow> rows, ScanSnapshot? snapshot,
        OverviewScanContext? context, string? networkId, string? subnet, DateTimeOffset now,
        bool storageUnavailable)
    {
        if (storageUnavailable || string.IsNullOrWhiteSpace(networkId) || subnet is null)
            return new([], [], [], false, storageUnavailable ? "Saved inventory or assignments unavailable." : "Select an identified network.");
        var applicable = snapshot is not null && snapshot.NetworkId == networkId && snapshot.Subnet == subnet
            && context?.Subnet == subnet;
        var alive = applicable ? snapshot!.Results.Where(result => result.Status == HostStatus.Alive).ToArray() : [];
        bool Responded(ScanResultRow row)
        {
            if (!applicable || row.IsFingOnly) return false;
            if (row.LinkedDevice is { } linked)
                return alive.Any(response => response.MacAddress is { } mac
                    && linked.Members.Any(member => member.Mac == mac.ToString()));
            if (row.VirtualDevice is { } slot)
                return slot.NetworkId == networkId && slot.Subnet == subnet
                    && alive.Any(response => response.MacAddress is { } mac
                        && slot.History.Any(connection => connection.Mac == mac.ToString()
                            && connection.Observation.Address == response.AddressText
                            && connection.Observation.LastChecked == snapshot!.CompletedAt));
            // The scoped snapshot, not another network's representative address, is authoritative.
            if (row.MacAddress is { } identified)
                return alive.Any(response => response.MacAddress?.ToString() == identified.ToString());
            // MAC-less rows remain current-scan evidence, never equipment matched to saved data by IP.
            return alive.Any(response => response.MacAddress is null && response.AddressText == row.AddressText);
        }
        var logical = rows.DistinctBy(row => row.IdentityKey).Where(row => !row.IsFingOnly).ToArray();
        var responders = logical.Where(Responded).ToArray();
        var retained = logical.Where(row => responders.Contains(row)
            || row.GetHistorySummary(networkId, subnet).LastSeen is not null).ToArray();
        var unlabeled = responders.Where(row => row.PersonId is null && row.RoomId is null).ToArray();
        var suitable = applicable && snapshot!.State == ScanCheckpointState.Complete
            && context!.Status == ScanDisplayStatus.Completed && now - snapshot.CompletedAt <= TimeSpan.FromHours(2)
            && snapshot.CompletedAt <= now;
        return new(retained, responders, unlabeled, suitable && responders.Length > 0 && unlabeled.Length == 0,
            applicable ? null : "No applicable scan for the selected network and subnet.")
        {
            UnlabeledPreview = unlabeled.Select(row =>
            {
                var first = row.GetHistorySummary(networkId, subnet).FirstSeen;
                var age = first is null || first > now ? "Unknown"
                    : $"{FormatFirstSeenAge(now - first.Value)} ago";
                var mac = row.MacAddress?.GetAddressBytes();
                var vendor = mac is { Length: > 0 } && (mac[0] & 2) != 0
                    ? "Randomized MAC" : DeviceVendorPresentation.DisplayText(row.Result?.VendorName ?? "Unknown");
                return new OverviewUnlabeledPreview(row.NameText == "-" ? row.AddressText : row.NameText, age, vendor,
                    row.AddressText, mac is { Length: > 0 } && (mac[0] & 2) != 0
                        ? "Locally administered MAC; this does not prove random generation or rotation."
                        : DeviceVendorPresentation.Description(row.Result?.VendorName ?? "Unknown"));
            }).ToArray(),
            RetainedOnline = retained.Count(row => responders.Contains(row)
                || row.GetHistorySummary(networkId, subnet).Latest?.Present == true),
            RetainedOffline = retained.Count(row => !responders.Contains(row)
                && row.GetHistorySummary(networkId, subnet).Latest?.Present == false)
        };
    }

    internal static string FormatFirstSeenAge(TimeSpan age) => age.TotalDays >= 60
        ? $"{(int)(age.TotalDays / 30):N0} months" : age.TotalDays >= 30 ? "1 month"
        : age.TotalDays >= 2 ? $"{(int)age.TotalDays:N0} days" : age.TotalDays >= 1 ? "1 day"
        : age.TotalHours >= 2 ? $"{(int)age.TotalHours:N0} hours" : age.TotalHours >= 1 ? "1 hour"
        : age.TotalMinutes >= 2 ? $"{(int)age.TotalMinutes:N0} minutes" : age.TotalMinutes >= 1 ? "1 minute" : "a few seconds";
}

internal sealed record OverviewUnlabeledPreview(string Name, string FirstSeen, string Vendor, string Address, string VendorDescription)
{
    public string AccessibleDescription => $"Device: {Name}. Online in last scan. First seen: {FirstSeen}. Vendor: {Vendor}. Address: {Address}. {VendorDescription}";
    public string FirstSeenDescription => $"First seen: {FirstSeen}";
    public string DeviceDescription => $"Device: {Name}. Address: {Address}. Online in last scan.";
    public string VendorAccessibleDescription => $"Vendor: {Vendor}. {VendorDescription}";
}
