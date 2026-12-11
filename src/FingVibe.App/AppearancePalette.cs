using FingVibe.Core.Models;

namespace FingVibe.App;

internal sealed record AppearancePalette(
    bool IsDark, uint Page, uint Header, uint Border, uint Card, uint Control, uint Hover, uint Pressed, uint AlternateRow)
{
    public static AppearancePalette For(AppearanceSettings settings)
    {
        if (settings.ColorPreset is null)
            return For(settings.Theme);
        var dark = AppearanceModes.IsDark(settings.Theme);
        if (settings.ColorPreset == "default")
            return For(dark ? ThemeVariant.StandardDark : ThemeVariant.StandardLight);
        if (settings.ColorPreset == "plain")
            return dark ? For(ThemeVariant.OledDark)
                : new(false, 0xFFFFFF, 0xF5F5F5, 0x8A8A8A, 0xFFFFFF, 0xFFFFFF, 0xEEEEEE, 0xDDDDDD, 0xF3F3F3);
        var tint = PrimaryColor(settings);
        uint Surface(double amount) => Mix(dark ? 0x101216u : 0xFFFFFFu, tint, amount);
        var palette = settings.ColorPreset switch
        {
            "gold" when !dark => For(ThemeVariant.WarmLight),
            "iris" => For(dark ? ThemeVariant.ColorfulDark : ThemeVariant.ColorfulLight),
            _ => new(dark, Surface(dark ? .10 : .13), Surface(dark ? .16 : .23),
                Surface(dark ? .38 : .42), Surface(dark ? .13 : .04), Surface(dark ? .18 : .08),
                Surface(dark ? .23 : .20), Surface(dark ? .15 : .30), Surface(dark ? .20 : .12))
        };
        var boost = dark ? .04 : .18;
        return palette with
        {
            Page = Mix(palette.Page, tint, boost),
            Header = Mix(palette.Header, tint, boost * .7),
            Card = Mix(palette.Card, tint, boost * .7),
            Control = Mix(palette.Control, tint, boost * .7),
            Hover = Mix(palette.Hover, tint, boost * .5),
            Pressed = Mix(palette.Pressed, tint, boost * .5),
            AlternateRow = Mix(palette.AlternateRow, tint, boost * .7)
        };
    }

    public static uint PrimaryColor(AppearanceSettings settings) =>
        AppearanceChoices.ColorId(settings) == "custom" ? settings.CustomColor
            : AppearanceChoices.Colors.Single(choice => choice.Id == AppearanceChoices.ColorId(settings)).Color;

    private static uint Mix(uint background, uint tint, double amount)
    {
        uint Channel(int shift) => (uint)Math.Round(((background >> shift) & 255) * (1 - amount)
            + ((tint >> shift) & 255) * amount);
        return Channel(16) << 16 | Channel(8) << 8 | Channel(0);
    }

    public static AppearancePalette For(ThemeVariant theme) => theme switch
    {
        ThemeVariant.WarmLight => new(false, 0xFFF8EE, 0xF3E8D8, 0xD8C8B4, 0xFFFCF5, 0xFFF4E4, 0xF3E4CF, 0xE8D7BE, 0xF6E9D6),
        ThemeVariant.StandardDark => new(true, 0x111318, 0x20242B, 0x3A414B, 0x1B1E24, 0x292D35, 0x343944, 0x20242B, 0x2B313A),
        ThemeVariant.OledDark => new(true, 0x000000, 0x101010, 0x343434, 0x000000, 0x151515, 0x252525, 0x080808, 0x191919),
        ThemeVariant.ColorfulLight => new(false, 0xEEF0FF, 0xE1E5FA, 0xACB5DD, 0xF7F8FF, 0xE9EDFF, 0xDDE3FA, 0xCCD5F3, 0xE8ECFA),
        ThemeVariant.ColorfulDark => new(true, 0x13152B, 0x242846, 0x545E90, 0x1D213D, 0x2D3458, 0x3B456E, 0x222A4B, 0x2B3150),
        _ => new(false, 0xF6F7F9, 0xECEFF3, 0xD5DAE2, 0xFFFFFF, 0xFFFFFF, 0xF0F2F5, 0xE5E8ED, 0xEDF1F6)
    };
}
