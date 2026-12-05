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
        new("gold", "Yellow gold", 0xEAC45C),
        new("orange", "Soft orange", 0xF0A46F),
        new("rose", "Rose", 0xDF82A8),
        new("blue", "Blue", 0x619DDF),
        new("iris", "Iris", 0x8E9BDF),
        new("violet", "Violet", 0xBA83D5),
        new("seafoam", "Seafoam", 0x62B6CF),
        new("mint", "Mint", 0x70C5A3),
        new("green", "Green", 0xA4C36C),
        new("slate", "Slate", 0x7895B2),
        new("gray", "Gray", 0xAAAAAA),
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
