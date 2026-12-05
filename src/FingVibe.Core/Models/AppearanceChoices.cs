namespace FingVibe.Core.Models;

public sealed record AppearanceColorChoice(string Id, string Name, uint Color)
{
    public string DisplayName(ThemeVariant theme) => Id == "plain"
        ? AppearanceModes.IsDark(theme) ? "Plain black" : "Plain white"
        : Name;
}

public static class AppearanceChoices
{
    public static IReadOnlyList<AppearanceColorChoice> Colors { get; } =
    [
        new("default", "Default", 0xC6CDD5),
        new("plain", "Plain white / black", 0xFFFFFF),
        new("gold", "Yellow gold", 0xEACB76),
        new("orange", "Soft orange", 0xECA77D),
        new("rose", "Rose", 0xD78BA7),
        new("blue", "Blue", 0x7FAAD4),
        new("iris", "Iris", 0xACB5DD),
        new("violet", "Violet", 0xB595CF),
        new("seafoam", "Seafoam", 0x85BBC8),
        new("mint", "Mint", 0x89C6B3),
        new("green", "Green", 0x97B990),
        new("slate", "Slate", 0x8B9DAE),
        new("gray", "Gray", 0xABADB3),
        new("custom", "Custom", 0x7FAAD4)
    ];

    public static IReadOnlyList<string> HeaderImages { get; } =
        ["architecture", "nodes", "circuits", "none", "custom"];
    public static IReadOnlyList<string> Fonts { get; } =
        ["Default", "Segoe UI", "Segoe UI Variable", "Arial", "Bahnschrift", "Calibri", "Candara", "Century Gothic",
         "Corbel", "Georgia", "Lucida Sans Unicode", "Tahoma", "Trebuchet MS", "Verdana"];

    public static string ColorId(AppearanceSettings settings) => settings.ColorPreset ?? settings.Theme switch
    {
        ThemeVariant.WarmLight => "gold",
        ThemeVariant.OledDark => "plain",
        ThemeVariant.ColorfulLight or ThemeVariant.ColorfulDark => "iris",
        _ => "default"
    };

    public static bool IsValidColor(string? id) => id is null || Colors.Any(choice => choice.Id == id);
}
