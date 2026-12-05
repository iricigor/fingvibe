namespace FingVibe.Core.Models;

public enum WindowBackdrop
{
    Solid,
    Mica,
    MicaAlt,
    Acrylic,
    // Appended so previously saved numeric values keep their meaning.
    ThinAcrylic
}

public enum ThemeVariant
{
    StandardLight,
    WarmLight,
    StandardDark,
    OledDark,
    ColorfulLight,
    ColorfulDark
}

public sealed record AppearanceSettings(
    WindowBackdrop Backdrop = WindowBackdrop.Solid,
    ThemeVariant Theme = ThemeVariant.StandardLight,
    string? ColorPreset = null,
    uint CustomColor = 0x7FAAD4,
    string HeaderImage = "architecture",
    string Font = "Default");
