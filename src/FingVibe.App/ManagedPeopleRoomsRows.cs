using FingVibe.Core.Models;

namespace FingVibe.App;

public sealed record ManagedPersonListRow(ManagedPerson Person, string DeviceCountText, string RespondedCountText)
{
    public int? OverviewResponseCount { get; init; }
    public IReadOnlyList<OverviewPersonDeviceIcon> OverviewDevices { get; init; } = [];
    public bool HasOverviewResponse => OverviewResponseCount > 0;
    public bool HasNoOverviewResponse => !HasOverviewResponse;
    public bool HasKnownNoOverviewResponse => OverviewDevices.Count > 0 && OverviewDevices.All(device => device.Responded == false);
    public string OverviewStatusGlyph => HasKnownNoOverviewResponse ? "\uE711" : "\uE897";
    public string OverviewStatusText => OverviewResponseCount is null ? "Evidence unavailable"
        : OverviewDevices.Count == 0 ? "No assigned devices"
        : HasOverviewResponse ? $"{OverviewResponseCount:N0} responding"
        : HasKnownNoOverviewResponse ? "No response" : "Unknown";
    public double OverviewOpacity => HasOverviewResponse ? 1 : 0.6;
    public string OverviewAccessibleName => OverviewResponseCount is { } count
        ? $"{Person.Name}: {count:N0} assigned devices responded in the latest applicable scan. Not human presence. "
            + (OverviewDevices.Count == 0 ? "No assigned devices." : string.Join(" ", OverviewDevices.Select(device => device.Description)))
        : $"{Person.Name}: response evidence unavailable.";
    public string ActionsLabel => $"Actions for {Person.Name}";
    public string EditLabel => $"Edit {Person.Name}";
    public string DeleteLabel => $"Delete {Person.Name}";
    public string IconGlyph => PeopleRoomsIcons.Resolve(PeopleRoomsIcons.People, Person.IconId).Glyph;
}

public sealed record OverviewPersonDeviceIcon(AssignedDeviceListRow AssignedDevice, bool? Responded)
{
    public string Glyph => AssignedDevice.ScanResult?.IconGlyph ?? DeviceIconCatalog.ForType(DeviceType.Unknown).Glyph;
    public string FontFamily => AssignedDevice.ScanResult?.IconFontFamily ?? DeviceIconCatalog.FluentFont;
    public double Opacity => Responded == true ? 1 : 0.35;
    public string Description => $"{AssignedDevice.NameText}: {AssignedDevice.ScanResult?.IconText ?? "Unknown device type"}; "
        + (Responded is null ? "response evidence unavailable." : Responded == true ? "online in last scan." : "no response in last scan.");
}

public sealed record ManagedRoomListRow(ManagedRoom Room, string DeviceCountText, string RespondedCountText)
{
    public string ActionsLabel => $"Actions for {Room.Name}";
    public string EditLabel => $"Edit {Room.Name}";
    public string DeleteLabel => $"Delete {Room.Name}";
    public string IconGlyph => PeopleRoomsIcons.Resolve(PeopleRoomsIcons.Rooms, Room.IconId).Glyph;
}

public sealed record AssignedDeviceListRow(string IdentityKey, ScanResultRow? ScanResult)
{
    public string UsageCategoryLabel { get; init; } = "Usage category unavailable";
    public string NameText => ScanResult?.NameText ?? "Not observed in the last scan";
    public string AddressText => ScanResult?.AddressText ?? "-";
    public string StatusText => ScanResult?.StatusLabel ?? "Historical assignment";
    public string StatusContext => ScanResult?.StatusContext ?? "No local observation or imported inventory record.";
    public string MacAddressText => ScanResult?.MacAddressText
        ?? string.Join("-", Enumerable.Range(0, 6).Select(index => IdentityKey.Substring(index * 2, 2)));
}
