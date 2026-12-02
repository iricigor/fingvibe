namespace FingVibe.Core.Models;

public enum DeviceOperatingSystem
{
    Unknown,
    Windows,
    Android,
    Linux,
    MacOS,
    IOS,
    Other
}

public enum DeviceType
{
    Unknown,
    Computer,
    Phone,
    Tablet,
    Router,
    Printer,
    MediaDevice,
    Storage,
    GameConsole,
    SmartDevice,
    Laptop,
    Desktop,
    Server,
    SingleBoardComputer,
    Smartwatch,
    EReader,
    AccessPoint,
    NetworkSwitch,
    MeshNode,
    WifiExtender,
    Modem,
    SmartTv,
    StreamingPlayer,
    Speaker,
    SmartSpeaker,
    AvReceiver,
    Scanner,
    MultifunctionPrinter,
    Refrigerator,
    WashingMachine,
    Dishwasher,
    Oven,
    AirConditioner,
    AirPurifier,
    SmartPlug,
    SmartBulb,
    LightStrip,
    WallSwitch,
    Dimmer,
    Thermostat,
    TemperatureSensor,
    HumiditySensor,
    AirQualitySensor,
    MotionSensor,
    DoorWindowSensor,
    WaterLeakSensor,
    SmokeDetector,
    CarbonMonoxideDetector,
    SmartLock,
    VideoDoorbell,
    SecurityCamera,
    Alarm,
    Blinds,
    IrrigationController,
    RobotVacuum,
    EnergyMeter,
    SmartHomeHub
}

public sealed record DeviceClassification(
    DeviceOperatingSystem OperatingSystem = DeviceOperatingSystem.Unknown,
    DeviceType Type = DeviceType.Unknown,
    string OperatingSystemEvidence = "No reliable OS evidence advertised.",
    string TypeEvidence = "No reliable device-type evidence advertised.",
    bool OperatingSystemIsInferred = false,
    bool TypeIsInferred = false)
{
    public static DeviceClassification Unknown { get; } = new();
}

public sealed record DeviceClassificationOverride(
    DeviceOperatingSystem? OperatingSystem = null,
    DeviceType? Type = null,
    DeviceType? Icon = null,
    string? Brand = null,
    string? Family = null,
    string? Model = null)
{
    public string? IconId { get; init; }

    public bool IsEmpty => OperatingSystem is null && Type is null && Icon is null
        && IconId is null && Brand is null && Family is null && Model is null;

    public bool HasValidValues() =>
        (OperatingSystem is null || Enum.IsDefined(OperatingSystem.Value))
        && (Type is null || Enum.IsDefined(Type.Value))
        && (Icon is null || Enum.IsDefined(Icon.Value))
        && (IconId is null || !string.IsNullOrWhiteSpace(IconId))
        && new[] { Brand, Family, Model }.All(value => value is null || !string.IsNullOrWhiteSpace(value));
}

public static class DeviceClassificationLabels
{
    public static string Label(this DeviceOperatingSystem value) => value switch
    {
        DeviceOperatingSystem.MacOS => "macOS",
        DeviceOperatingSystem.IOS => "iOS/iPadOS",
        _ => value.ToString()
    };

    public static string Label(this DeviceType value) => value switch
    {
        DeviceType.Router => "Router/access point",
        DeviceType.MediaDevice => "TV/media device",
        DeviceType.Storage => "NAS/storage",
        DeviceType.GameConsole => "Game console",
        DeviceType.SmartDevice => "IoT/smart device",
        DeviceType.SingleBoardComputer => "Single-board computer",
        DeviceType.EReader => "E-reader",
        DeviceType.AccessPoint => "Access point",
        DeviceType.NetworkSwitch => "Network switch",
        DeviceType.MeshNode => "Mesh node",
        DeviceType.WifiExtender => "Wi-Fi extender",
        DeviceType.SmartTv => "Smart TV",
        DeviceType.StreamingPlayer => "Streaming player",
        DeviceType.SmartSpeaker => "Smart speaker",
        DeviceType.AvReceiver => "AV receiver",
        DeviceType.MultifunctionPrinter => "Multifunction printer",
        DeviceType.WashingMachine => "Washing machine",
        DeviceType.AirConditioner => "Air conditioner",
        DeviceType.AirPurifier => "Air purifier",
        DeviceType.SmartPlug => "Smart plug",
        DeviceType.SmartBulb => "Smart bulb",
        DeviceType.LightStrip => "Light strip",
        DeviceType.WallSwitch => "Wall switch",
        DeviceType.TemperatureSensor => "Temperature sensor",
        DeviceType.HumiditySensor => "Humidity sensor",
        DeviceType.AirQualitySensor => "Air quality sensor",
        DeviceType.MotionSensor => "Motion sensor",
        DeviceType.DoorWindowSensor => "Door/window sensor",
        DeviceType.WaterLeakSensor => "Water leak sensor",
        DeviceType.SmokeDetector => "Smoke detector",
        DeviceType.CarbonMonoxideDetector => "CO detector",
        DeviceType.SmartLock => "Smart lock",
        DeviceType.VideoDoorbell => "Video doorbell",
        DeviceType.SecurityCamera => "Security camera",
        DeviceType.Alarm => "Alarm / siren",
        DeviceType.Blinds => "Blinds / curtains",
        DeviceType.IrrigationController => "Irrigation controller",
        DeviceType.RobotVacuum => "Robot vacuum",
        DeviceType.EnergyMeter => "Energy meter",
        DeviceType.SmartHomeHub => "Smart home hub",
        _ => value.ToString()
    };
}
