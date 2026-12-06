using FingVibe.Core.Models;

namespace FingVibe.App;

public sealed record ManagedPersonListRow(ManagedPerson Person, string DeviceCountText, string RespondedCountText)
{
    public int? OverviewResponseCount { get; init; }
    public bool HasOverviewResponse => OverviewResponseCount > 0;
    public bool HasNoOverviewResponse => !HasOverviewResponse;
    public string OverviewStatusGlyph => OverviewResponseCount is null ? "\uE897" : "\uE711";
    public double OverviewOpacity => HasOverviewResponse ? 1 : 0.6;
    public string OverviewAccessibleName => OverviewResponseCount is { } count
        ? $"{Person.Name}: {count:N0} assigned devices responded in the latest applicable scan. Not human presence."
        : $"{Person.Name}: response evidence unavailable.";
    public string ActionsLabel => $"Actions for {Person.Name}";
    public string IconGlyph => PeopleRoomsIcons.Resolve(PeopleRoomsIcons.People, Person.IconId).Glyph;
}

public sealed record ManagedRoomListRow(ManagedRoom Room, string DeviceCountText, string RespondedCountText)
{
    public string ActionsLabel => $"Actions for {Room.Name}";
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
