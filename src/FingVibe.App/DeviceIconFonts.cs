using Microsoft.UI.Xaml.Media;

namespace FingVibe.App;

public static class DeviceIconFonts
{
    private static readonly FontFamily Fluent = new(DeviceIconCatalog.FluentFont);
    private static readonly FontFamily Awesome = new(DeviceIconCatalog.AwesomeFont);

    public static FontFamily Family(string name) => name == DeviceIconCatalog.AwesomeFont ? Awesome : Fluent;
}
