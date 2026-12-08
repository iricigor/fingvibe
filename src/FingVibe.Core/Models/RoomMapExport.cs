namespace FingVibe.Core.Models;

public sealed record RoomMapExportSnapshot(
    RoomMapProjection Projection,
    bool OnlyOnline,
    DateTimeOffset? ObservedAt)
{
    public const string Disclaimer =
        "Conceptual map - not discovered topology, verified Internet access, or physical-room detection.";

    public string ObservationText => ObservedAt is { } time
        ? $"Latest observation: {time:yyyy-MM-dd HH:mm:ss zzz}"
        : "Latest observation: unavailable (no local scan evidence)";

    public string Summary => $"{(OnlyOnline ? "Only online" : "All devices")} - "
        + $"{Projection.Rooms.Count(room => room.Id is not null)} saved rooms - "
        + $"{Projection.Devices.Count} devices";

    public static RoomMapExportSnapshot Create(
        DeviceInventoryData data, LanNetwork network, string? networkId, bool onlyOnline)
    {
        var source = RoomMapProjection.Create(data, network, networkId);
        var projection = source with
        {
            Rooms = source.Rooms.Select(room => room with
            {
                Devices = room.Devices.Where(Include).ToArray()
            }).ToArray(),
            UnassignedDevices = source.UnassignedDevices.Where(Include).ToArray()
        };
        var observations = data.Devices.Values.SelectMany(device => device.Observations)
            .Concat(data.VirtualDevices.SelectMany(device => device.History.Select(item => item.Observation)))
            .Where(item => item.NetworkId == networkId
                && string.Equals(item.Subnet, network.Cidr, StringComparison.OrdinalIgnoreCase))
            .Select(item => (DateTimeOffset?)item.LastChecked);
        return new(projection, onlyOnline, observations.Max());

        bool Include(RoomMapDevice device) => !onlyOnline || device.Status == RoomMapDeviceStatus.Online;
    }

    public RoomMapProjection ForLabels(bool hideIdentifyingLabels)
    {
        if (!hideIdentifyingLabels) return Projection;

        var devices = Projection.Devices.Select((device, index) => device with
        {
            Name = $"Device {index + 1}",
            Address = string.Empty
        }).ToDictionary(device => device.IdentityKey, StringComparer.Ordinal);
        var roomNumber = 0;
        return Projection with
        {
            NetworkLabel = "Room map",
            Network = null,
            NetworkId = null,
            Rooms = Projection.Rooms.Select(room =>
            {
                var name = room.Id is null ? "Gateway" : $"Room {++roomNumber}";
                return room with
                {
                    Name = name,
                    ShortName = name,
                    PlaceholderText = room.IsPlaceholder
                        ? "No unique saved gateway is identified."
                        : null,
                    Devices = room.Devices.Select(device => devices[device.IdentityKey]).ToArray()
                };
            }).ToArray(),
            UnassignedDevices = Projection.UnassignedDevices.Select(device => devices[device.IdentityKey]).ToArray()
        };
    }
}

public readonly record struct RoomMapExportSize(int Width, int Height)
{
    public static RoomMapExportSize Create(double width, double height, int scale)
    {
        if (scale is not (1 or 2))
            throw new ArgumentOutOfRangeException(nameof(scale), "Choose Standard (1x) or High (2x).");
        var pixelWidth = Math.Ceiling(width * scale);
        var pixelHeight = Math.Ceiling(height * scale);
        if (!double.IsFinite(pixelWidth) || !double.IsFinite(pixelHeight)
            || pixelWidth < 1 || pixelHeight < 1
            || pixelWidth > 8192 || pixelHeight > 8192
            || pixelWidth * pixelHeight > 16_000_000)
        {
            throw new ArgumentException(
                "The full map is too large for this PNG resolution (maximum 8192 px per side and 16 megapixels). "
                + "Choose Standard resolution or reduce the map using Only online.");
        }
        return new((int)pixelWidth, (int)pixelHeight);
    }
}
