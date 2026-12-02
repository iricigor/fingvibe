using System.Diagnostics;
using FingVibe.Core.Models;

namespace FingVibe.App;

public sealed record DeviceIconChoice(
    string Id, string Label, string Glyph, string FontFamily, string Category, DeviceType? LegacyType = null);

public static class DeviceIconCatalog
{
    public const string FluentFont = "Segoe Fluent Icons";
    public const string AwesomeFont = "ms-appx:///Assets/Fonts/FontAwesomeFree-Solid.ttf#Font Awesome 6 Free";

    private static readonly IReadOnlyDictionary<DeviceType, string> Defaults = new Dictionary<DeviceType, string>
    {
        [DeviceType.Laptop] = "laptop", [DeviceType.Desktop] = "desktop", [DeviceType.Server] = "server",
        [DeviceType.SingleBoardComputer] = "microchip", [DeviceType.Smartwatch] = "clock", [DeviceType.EReader] = "book-open",
        [DeviceType.AccessPoint] = "wifi", [DeviceType.NetworkSwitch] = "network-wired", [DeviceType.MeshNode] = "cubes",
        [DeviceType.WifiExtender] = "tower-broadcast", [DeviceType.Modem] = "ethernet", [DeviceType.SmartTv] = "tv",
        [DeviceType.StreamingPlayer] = "circle-play", [DeviceType.Speaker] = "volume-high",
        [DeviceType.SmartSpeaker] = "microphone-lines", [DeviceType.AvReceiver] = "sliders",
        [DeviceType.Scanner] = "file-image", [DeviceType.MultifunctionPrinter] = "print",
        [DeviceType.Refrigerator] = "snowflake", [DeviceType.WashingMachine] = "water",
        [DeviceType.Dishwasher] = "utensils", [DeviceType.Oven] = "fire",
        [DeviceType.AirConditioner] = "fan", [DeviceType.AirPurifier] = "wind",
        [DeviceType.SmartPlug] = "plug", [DeviceType.SmartBulb] = "lightbulb", [DeviceType.LightStrip] = "grip-lines",
        [DeviceType.WallSwitch] = "toggle-on", [DeviceType.Dimmer] = "sliders", [DeviceType.Thermostat] = "temperature-half",
        [DeviceType.TemperatureSensor] = "temperature-quarter", [DeviceType.HumiditySensor] = "droplet",
        [DeviceType.AirQualitySensor] = "wind", [DeviceType.MotionSensor] = "person-walking",
        [DeviceType.DoorWindowSensor] = "door-open", [DeviceType.WaterLeakSensor] = "water",
        [DeviceType.SmokeDetector] = "fire", [DeviceType.CarbonMonoxideDetector] = "smog",
        [DeviceType.SmartLock] = "lock", [DeviceType.VideoDoorbell] = "bell", [DeviceType.SecurityCamera] = "video",
        [DeviceType.Alarm] = "bullhorn", [DeviceType.Blinds] = "bars", [DeviceType.IrrigationController] = "seedling",
        [DeviceType.RobotVacuum] = "robot", [DeviceType.EnergyMeter] = "gauge-high", [DeviceType.SmartHomeHub] = "cubes"
    };

    public static IReadOnlyList<DeviceIconChoice> Choices { get; } = Array.AsReadOnly(
        Enum.GetValues<DeviceType>().Where(type => !Defaults.ContainsKey(type)).Select(Legacy).Concat(new[]
        {
            Solid("laptop", "Laptop", "\uF109", "Computers"),
            Solid("desktop", "Desktop", "\uF390", "Computers"),
            Solid("server", "Server", "\uF233", "Computers"),
            Solid("microchip", "Microchip", "\uF2DB", "Smart home & IoT"),
            Solid("clock", "Clock", "\uF017", "Mobile"),
            Solid("book-open", "Open book", "\uF518", "Mobile"),
            Solid("wifi", "Wi-Fi", "\uF1EB", "Networking"),
            Solid("network-wired", "Network", "\uF6FF", "Networking"),
            Solid("cubes", "Cube", "\uF1B3", "Smart home & IoT"),
            Solid("tower-broadcast", "Broadcast tower", "\uF519", "Networking"),
            Solid("ethernet", "Ethernet", "\uF796", "Networking"),
            Solid("tv", "TV", "\uF26C", "Media"),
            Solid("circle-play", "Play circle", "\uF144", "Media"),
            Solid("volume-high", "Volume", "\uF028", "Media"),
            Solid("microphone-lines", "Microphone", "\uF3C9", "Media"),
            Solid("sliders", "Sliders", "\uF1DE", "Smart home & IoT"),
            Solid("file-image", "Image file", "\uF1C5", "Office"),
            Solid("print", "Printer", "\uF02F", "Office"),
            Solid("snowflake", "Snowflake", "\uF2DC", "Smart home & IoT"),
            Solid("water", "Water", "\uF773", "Smart home & IoT"),
            Solid("utensils", "Utensils", "\uF2E7", "Appliances"),
            Solid("fire", "Fire", "\uF06D", "Smart home & IoT"),
            Solid("fan", "Fan", "\uF863", "Smart home & IoT"),
            Solid("wind", "Wind", "\uF72E", "Smart home & IoT"),
            Solid("plug", "Power plug", "\uF1E6", "Smart home & IoT"),
            Solid("lightbulb", "Light bulb", "\uF0EB", "Smart home & IoT"),
            Solid("grip-lines", "Light strip", "\uF7A4", "Smart home & IoT"),
            Solid("toggle-on", "Toggle switch", "\uF205", "Smart home & IoT"),
            Solid("temperature-half", "Thermometer", "\uF2C9", "Smart home & IoT"),
            Solid("temperature-quarter", "Temperature", "\uF2CB", "Smart home & IoT"),
            Solid("droplet", "Droplet", "\uF043", "Smart home & IoT"),
            Solid("person-walking", "Motion", "\uF554", "Smart home & IoT"),
            Solid("door-open", "Open door", "\uF52B", "Smart home & IoT"),
            Solid("smog", "Smog", "\uF75F", "Smart home & IoT"),
            Solid("lock", "Lock", "\uF023", "Smart home & IoT"),
            Solid("bell", "Bell", "\uF0F3", "Smart home & IoT"),
            Solid("video", "Video camera", "\uF03D", "Smart home & IoT"),
            Solid("bullhorn", "Alarm", "\uF0A1", "Smart home & IoT"),
            Solid("bars", "Blinds", "\uF0C9", "Smart home & IoT"),
            Solid("seedling", "Seedling", "\uF4D8", "Smart home & IoT"),
            Solid("robot", "Robot", "\uF544", "Smart home & IoT"),
            Solid("gauge-high", "Gauge", "\uF625", "Smart home & IoT"),
            Solid("power-off", "Power button", "\uF011", "Smart home & IoT"),
            Solid("bolt", "Bolt", "\uF0E7", "Smart home & IoT"),
            Solid("sun", "Sun", "\uF185", "Smart home & IoT"),
            Solid("leaf", "Leaf", "\uF06C", "Smart home & IoT"),
            Solid("shield-halved", "Shield", "\uF3ED", "Smart home & IoT"),
            Solid("key", "Key", "\uF084", "Smart home & IoT"),
            Solid("eye", "Eye", "\uF06E", "Smart home & IoT")
        }).ToArray());

    public static DeviceIconChoice ForType(DeviceType type) => Defaults.TryGetValue(type, out var asset)
        ? Choices.First(choice => choice.Id == "fa-solid:" + asset) : Legacy(type);

    public static DeviceIconChoice Resolve(DeviceType type, DeviceType? legacy = null, string? id = null, bool virtualDevice = false)
    {
        if (id is not null)
        {
            var choice = Choices.FirstOrDefault(item => item.Id == id);
            if (choice is not null) return choice;
            Trace.TraceWarning("Unavailable device icon ID '{0}'; retained while displaying a generic icon.", id);
            return Legacy(DeviceType.Unknown) with { Id = id, Label = "Unavailable saved icon (generic)" };
        }
        return legacy is { } saved ? ForType(saved)
            : virtualDevice ? new("virtual", "Virtual device (multiple PCs)", "\uE975", FluentFont, "Other")
            : ForType(type);
    }

    private static DeviceIconChoice Solid(string asset, string label, string glyph, string category) =>
        new("fa-solid:" + asset, label, glyph, AwesomeFont, category);

    private static DeviceIconChoice Legacy(DeviceType type) =>
        new("legacy:" + type, type.Label(), type switch
        {
            DeviceType.Computer => "\uE7F8", DeviceType.Phone => "\uE8EA", DeviceType.Tablet => "\uE70A",
            DeviceType.Router => "\uE968", DeviceType.Printer => "\uE749", DeviceType.MediaDevice => "\uE7F4",
            DeviceType.Storage => "\uEDA2", DeviceType.GameConsole => "\uE7FC", DeviceType.SmartDevice => "\uEA80",
            _ => "\uE9CE"
        }, FluentFont, "Existing icons", type);
}
