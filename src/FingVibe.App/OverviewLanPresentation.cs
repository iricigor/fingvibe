using FingVibe.Core.Models;

namespace FingVibe.App;

internal sealed record OverviewLanSummary(
    IReadOnlyList<ScanResultRow> Retained, IReadOnlyList<ScanResultRow> Responders,
    IReadOnlyList<ScanResultRow> Unlabeled, bool CanCelebrate, string? Unavailable)
{
    internal int RetainedOnline { get; init; }
    internal bool CanIdentifyNonresponders { get; init; }
    internal bool HasRecentCompleteScan { get; init; }
    internal DateTimeOffset? ApplicableScanTime { get; init; }
    internal int RetainedOffline { get; init; }
    internal int RetainedUnknown => Retained.Count - RetainedOnline - RetainedOffline;
    internal IReadOnlyList<OverviewUnlabeledPreview> UnlabeledPreview { get; init; } = [];
    internal IReadOnlyDictionary<string, DeviceHistorySummary> RetainedHistory { get; init; } =
        new Dictionary<string, DeviceHistorySummary>(StringComparer.Ordinal);

    internal OverviewLanSummary WithUnavailableReview(string message) => this with
    {
        Unlabeled = [],
        UnlabeledPreview = [],
        CanCelebrate = false,
        Unavailable = message
    };

    internal static OverviewLanSummary Create(IEnumerable<ScanResultRow> rows, ScanSnapshot? snapshot,
        OverviewScanContext? context, string? networkId, string? subnet, DateTimeOffset now,
        bool storageUnavailable)
    {
        if (storageUnavailable || string.IsNullOrWhiteSpace(networkId) || subnet is null)
            return new([], [], [], false, storageUnavailable ? "Saved inventory or assignments unavailable." : "Select an identified network.");
        try
        {
            return CreateAvailable(rows, snapshot, context, networkId, subnet, now);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return new([], [], [], false, $"Overview evidence could not be loaded: {exception.Message}");
        }
    }

    private static OverviewLanSummary CreateAvailable(IEnumerable<ScanResultRow> rows, ScanSnapshot? snapshot,
        OverviewScanContext? context, string networkId, string subnet, DateTimeOffset now)
    {
        var applicable = snapshot is not null && snapshot.NetworkId == networkId && snapshot.Subnet == subnet
            && context?.Subnet == subnet;
        var alive = applicable ? snapshot!.Results.Where(result => result.Status == HostStatus.Alive).ToArray() : [];
        IEnumerable<ScanResult> Responses(ScanResultRow row)
        {
            if (!applicable || row.IsFingOnly) return [];
            if (row.LinkedDevice is { } linked)
                return alive.Where(response => response.MacAddress is { } mac
                    && linked.Members.Any(member => member.Mac == mac.ToString()));
            if (row.VirtualDevice is { } slot)
                return slot.NetworkId != networkId || slot.Subnet != subnet ? []
                    : alive.Where(response => response.MacAddress is { } mac
                        && slot.History.Any(connection => connection.Mac == mac.ToString()
                            && connection.Observation.Address == response.AddressText
                            && connection.Observation.LastChecked == snapshot!.CompletedAt));
            // The scoped snapshot, not another network's representative address, is authoritative.
            if (row.MacAddress is { } identified)
                return alive.Where(response => response.MacAddress?.ToString() == identified.ToString());
            // MAC-less rows remain current-scan evidence, never equipment matched to saved data by IP.
            return alive.Where(response => response.MacAddress is null && response.AddressText == row.AddressText);
        }
        var logical = rows.DistinctBy(row => row.IdentityKey).Where(row => !row.IsFingOnly).ToArray();
        var responders = logical.Where(row => Responses(row).Any()).ToArray();
        var history = logical.ToDictionary(row => row.IdentityKey, row => row.GetHistorySummary(networkId, subnet),
            StringComparer.Ordinal);
        var retained = logical.Where(row => responders.Contains(row)
            || history[row.IdentityKey].LastSeen is not null).ToArray();
        var unlabeled = responders.Where(row => row.UsageIdentity is null || row.PersonId is null && row.RoomId is null).ToArray();
        var suitable = applicable && snapshot!.State == ScanCheckpointState.Complete
            && context!.Status == ScanDisplayStatus.Completed && now - snapshot.CompletedAt <= TimeSpan.FromHours(2)
            && snapshot.CompletedAt <= now;
        return new(retained, responders, unlabeled, suitable && responders.Length > 0 && unlabeled.Length == 0,
            applicable ? null : "No applicable scan for the selected network and subnet.")
        {
            HasRecentCompleteScan = suitable,
            ApplicableScanTime = applicable ? snapshot!.CompletedAt : null,
            RetainedHistory = history,
            CanIdentifyNonresponders = applicable && snapshot!.State == ScanCheckpointState.Complete
                && context!.Status == ScanDisplayStatus.Completed && snapshot.CompletedAt <= now,
            UnlabeledPreview = unlabeled.Select(row =>
            {
                var response = Responses(row).OrderBy(result => result.AddressText != row.AddressText)
                    .ThenBy(result => result.AddressText, StringComparer.Ordinal).First();
                var first = history[row.IdentityKey].FirstSeen;
                var age = first is null || first > now ? "Unknown"
                    : $"{FormatFirstSeenAge(now - first.Value)} ago";
                var mac = row.MacAddress?.GetAddressBytes();
                var vendor = mac is { Length: > 0 } && (mac[0] & 2) != 0
                    ? "Randomized MAC" : DeviceVendorPresentation.DisplayText(row.Result?.VendorName ?? "Unknown");
                return new OverviewUnlabeledPreview(DeviceLabel(row.NameText, response.AddressText,
                    row.VirtualDevice?.AutomaticName, row.CustomName), age, vendor,
                    response.AddressText, mac is { Length: > 0 } && (mac[0] & 2) != 0
                        ? "Locally administered MAC; this does not prove random generation or rotation."
                        : DeviceVendorPresentation.Description(row.Result?.VendorName ?? "Unknown"))
                    { FirstSeenAt = first <= now ? first : null, Identity = row.IdentityKey };
            }).OrderByDescending(row => row.FirstSeenAt).ThenBy(row => row.Address, StringComparer.Ordinal).ToArray(),
            RetainedOnline = retained.Count(row => responders.Contains(row)
                || history[row.IdentityKey].Latest?.Present == true),
            RetainedOffline = retained.Count(row => !responders.Contains(row)
                && history[row.IdentityKey].Latest?.Present == false)
        };
    }

    internal IReadOnlyList<ManagedPersonListRow> PeopleRows(PeopleRoomsData peopleRooms, IReadOnlyList<AssignedDeviceListRow> assignedDevices)
    {
        var responders = Responders.Select(row => row.IdentityKey).ToHashSet(StringComparer.Ordinal);
        var retained = Retained.Select(row => row.IdentityKey).ToHashSet(StringComparer.Ordinal);
        return peopleRooms.People.Select(person =>
        {
            var icons = PeopleRoomsPresentation.AssignedTo(peopleRooms, assignedDevices, person.Id, null)
                .DistinctBy(row => row.IdentityKey)
                .Select(device => new OverviewPersonDeviceIcon(device,
                    Unavailable is not null ? null
                        : responders.Contains(device.IdentityKey) ? true
                        : CanIdentifyNonresponders && retained.Contains(device.IdentityKey) ? false : null))
                .ToArray();
            return new ManagedPersonListRow(person, PeopleRoomsPresentation.DeviceCount(icons.Length), string.Empty)
            {
                OverviewDevices = icons,
                OverviewResponseCount = Unavailable is null ? icons.Count(icon => icon.Responded == true) : null
            };
        }).ToArray();
    }

    internal static string DeviceLabel(string? name, string address, string? automaticPrivateName = null, string? customName = null)
    {
        var title = customName ?? DeviceTitle(name, address, automaticPrivateName);
        return title == address ? address : $"{title} · {address}";
    }

    internal static string DeviceTitle(string? name, string address, string? automaticPrivateName = null)
    {
        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed == "-" || trimmed == automaticPrivateName
            || System.Net.IPAddress.TryParse(trimmed, out _)
            || DeviceMatchSuggestions.CommonDefaultNames.Contains(trimmed.Split('.')[0], StringComparer.OrdinalIgnoreCase)
            || (new string(trimmed.Where(char.IsAsciiHexDigit).ToArray()).Length == 12
                && trimmed.All(character => char.IsAsciiHexDigit(character) || character is ':' or '-' or '.' or ' ')))
            return address;
        return trimmed;
    }

    internal static string FormatFirstSeenAge(TimeSpan age) => age.TotalDays >= 60
        ? $"{(int)(age.TotalDays / 30):N0} months" : age.TotalDays >= 30 ? "1 month"
        : age.TotalDays >= 2 ? $"{(int)age.TotalDays:N0} days" : age.TotalDays >= 1 ? "1 day"
        : age.TotalHours >= 2 ? $"{(int)age.TotalHours:N0} hours" : age.TotalHours >= 1 ? "1 hour"
        : age.TotalMinutes >= 2 ? $"{(int)age.TotalMinutes:N0} minutes" : age.TotalMinutes >= 1 ? "1 minute" : "a few seconds";
}

internal sealed record OverviewUnlabeledPreview(string Name, string FirstSeen, string Vendor, string Address, string VendorDescription)
{
    public DateTimeOffset? FirstSeenAt { get; init; }
    public string Identity { get; init; } = string.Empty;
    public string AccessibleDescription => $"Device: {Name}. Online in last scan. First seen: {FirstSeen}. Vendor: {Vendor}. Address: {Address}. {VendorDescription}";
    public string FirstSeenDescription => $"First seen: {FirstSeen}";
    public string DeviceDescription => $"Device: {Name}. Address: {Address}. Online in last scan.";
    public string VendorAccessibleDescription => $"Vendor: {Vendor}. {VendorDescription}";
}
