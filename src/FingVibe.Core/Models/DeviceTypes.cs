namespace FingVibe.Core.Models;

public static class DeviceTypes
{
    public static DeviceType? Parent(this DeviceType type) => type switch
    {
        DeviceType.Laptop or DeviceType.Desktop or DeviceType.Server or DeviceType.SingleBoardComputer => DeviceType.Computer,
        DeviceType.AccessPoint or DeviceType.NetworkSwitch or DeviceType.MeshNode or DeviceType.WifiExtender
            or DeviceType.Modem => DeviceType.Router,
        DeviceType.SmartTv or DeviceType.StreamingPlayer or DeviceType.Speaker or DeviceType.SmartSpeaker
            or DeviceType.AvReceiver => DeviceType.MediaDevice,
        DeviceType.MultifunctionPrinter => DeviceType.Printer,
        DeviceType.Smartwatch or DeviceType.EReader or DeviceType.Scanner => null,
        >= DeviceType.Refrigerator and <= DeviceType.SmartHomeHub => DeviceType.SmartDevice,
        _ => null
    };

    public static bool Includes(this DeviceType filter, DeviceType type) => filter == type || type.Parent() == filter;

    public static string Category(this DeviceType type) => type switch
    {
        DeviceType.Computer or DeviceType.Laptop or DeviceType.Desktop or DeviceType.Server
            or DeviceType.SingleBoardComputer => "Computers",
        DeviceType.Phone or DeviceType.Tablet or DeviceType.Smartwatch or DeviceType.EReader => "Mobile",
        DeviceType.Router or DeviceType.AccessPoint or DeviceType.NetworkSwitch or DeviceType.MeshNode
            or DeviceType.WifiExtender or DeviceType.Modem => "Networking",
        DeviceType.MediaDevice or DeviceType.SmartTv or DeviceType.StreamingPlayer or DeviceType.Speaker
            or DeviceType.SmartSpeaker or DeviceType.AvReceiver or DeviceType.GameConsole => "Media",
        DeviceType.Printer or DeviceType.Scanner or DeviceType.MultifunctionPrinter => "Office",
        >= DeviceType.Refrigerator and <= DeviceType.AirPurifier => "Appliances",
        DeviceType.SmartDevice or >= DeviceType.SmartPlug and <= DeviceType.SmartHomeHub => "Smart home & IoT",
        DeviceType.Storage => "Storage",
        _ => "Other"
    };
}
