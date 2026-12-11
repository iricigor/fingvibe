using FingVibe.App;
using FingVibe.Core.Models;
using Xunit;

namespace FingVibe.Core.Tests;

public sealed class AppearancePaletteTests
{
    [Theory]
    [InlineData(ThemeVariant.StandardLight, false)]
    [InlineData(ThemeVariant.WarmLight, false)]
    [InlineData(ThemeVariant.StandardDark, true)]
    [InlineData(ThemeVariant.OledDark, true)]
    [InlineData(ThemeVariant.ColorfulLight, false)]
    [InlineData(ThemeVariant.ColorfulDark, true)]
    public void For_SelectsExpectedRootTheme(ThemeVariant theme, bool isDark)
    {
        Assert.Equal(isDark, AppearancePalette.For(theme).IsDark);
    }

    [Fact]
    public void For_LegacySettingsKeepTheirExactPalette()
    {
        foreach (var theme in Enum.GetValues<ThemeVariant>())
            Assert.Equal(AppearancePalette.For(theme), AppearancePalette.For(new AppearanceSettings(Theme: theme)));
    }

    [Theory]
    [InlineData(ThemeVariant.WarmLight, 0xEAC45Cu)]
    [InlineData(ThemeVariant.ColorfulDark, 0x8E9BDFu)]
    public void PrimaryColor_PreservesLegacyColorSelectionAcrossModeChanges(ThemeVariant theme, uint expected)
    {
        var settings = new AppearanceSettings(Theme: theme);
        Assert.Equal(expected, AppearancePalette.PrimaryColor(settings));
        var switched = AppearanceModes.WithMode(settings, !AppearanceModes.IsDark(theme))
            with { ColorPreset = AppearanceChoices.ColorId(settings) };
        Assert.Equal(expected, AppearancePalette.PrimaryColor(switched));
    }

    [Fact]
    public void PrimaryColor_UsesSelectedPresetOrCustomColorIndependentlyOfHeaderImage()
    {
        foreach (var image in new[] { "none", "architecture", "custom" })
        {
            var settings = new AppearanceSettings(ColorPreset: "blue", CustomColor: 0x123456, HeaderImage: image);
            Assert.Equal(0x619DDFu, AppearancePalette.PrimaryColor(settings));
            Assert.Equal(0x123456u, AppearancePalette.PrimaryColor(settings with { ColorPreset = "custom" }));
        }
    }

    [Fact]
    public void For_AllPresetAndExtremeCustomSurfacesRetainReadableText()
    {
        static double Linear(uint channel)
        {
            var value = channel / 255.0;
            return value <= .04045 ? value / 12.92 : Math.Pow((value + .055) / 1.055, 2.4);
        }
        foreach (var dark in new[] { false, true })
        foreach (var choice in AppearanceChoices.Colors)
        foreach (var custom in new uint[] { 0, 0xFFFFFF, 0xFF0000, 0x00FF00, 0x0000FF, 0x123456 })
        {
            var settings = new AppearanceSettings(Theme: dark ? ThemeVariant.StandardDark : ThemeVariant.StandardLight,
                ColorPreset: choice.Id, CustomColor: custom);
            var palette = AppearancePalette.For(settings);
            Assert.Equal(dark, palette.IsDark);
            foreach (var rgb in new[] { palette.Page, palette.Header, palette.Card, palette.Control,
                         palette.Hover, palette.Pressed, palette.AlternateRow })
            {
                var luminance = .2126 * Linear((rgb >> 16) & 255) + .7152 * Linear((rgb >> 8) & 255)
                    + .0722 * Linear(rgb & 255);
                var contrast = dark ? 1.05 / (luminance + .05) : (luminance + .05) / .05;
                Assert.True(contrast >= 7, $"{choice.Id} {dark} {custom:X6}: {rgb:X6} contrast {contrast:F2}");
            }
        }
    }

    [Fact]
    public void LightColoredPresetsRemainRecognizableOnThePageAndContentCards()
    {
        foreach (var (id, pageMinimum, cardMinimum) in new[]
                 { ("blue", 30, 16), ("rose", 22, 12), ("gold", 35, 20), ("iris", 25, 14) })
        {
            var palette = AppearancePalette.For(new AppearanceSettings(
                Theme: ThemeVariant.StandardLight, ColorPreset: id));
            int Chroma(uint rgb)
            {
                var channels = new[] { (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255 };
                return (int)(channels.Max() - channels.Min());
            }
            Assert.True(Chroma(palette.Page) >= pageMinimum, $"{id} page tint is too faint.");
            Assert.True(Chroma(palette.Card) >= cardMinimum, $"{id} content tint is too faint.");
        }
    }

    [Fact]
    public void SimilarPresetFamiliesHaveDistinctLightPageAndCardColors()
    {
        int DistanceSquared(uint first, uint second) => new[] { 0, 8, 16 }.Sum(shift =>
        {
            var difference = (int)((first >> shift) & 255) - (int)((second >> shift) & 255);
            return difference * difference;
        });
        foreach (var (first, second) in new[]
                 { ("blue", "iris"), ("iris", "violet"), ("seafoam", "mint"),
                     ("mint", "green"), ("slate", "gray"), ("gold", "orange") })
        {
            var a = AppearancePalette.For(new AppearanceSettings(ColorPreset: first));
            var b = AppearancePalette.For(new AppearanceSettings(ColorPreset: second));
            Assert.True(DistanceSquared(a.Page, b.Page) >= 100, $"{first}/{second} page hues are too similar.");
            Assert.True(DistanceSquared(a.Card, b.Card) >= 20, $"{first}/{second} content hues are too similar.");
        }
    }

    [Fact]
    public void Plain_IsNearWhiteOrBlackWithoutChangingTheMaterialOrSelection()
    {
        var light = new AppearanceSettings(ColorPreset: "plain");
        Assert.Equal(0xFFFFFFu, AppearancePalette.For(light).Page);
        Assert.Equal(0u, AppearancePalette.For(AppearanceModes.WithMode(light, true)).Page);
        Assert.Equal(0xFFFFFFu, AppearancePalette.For(AppearanceModes.WithMode(
            AppearanceModes.WithMode(light, true), false)).Page);
    }

    [Fact]
    public void For_AllVariantsHaveDistinctPageAndControlColors()
    {
        var palettes = Enum.GetValues<ThemeVariant>().Select(AppearancePalette.For).ToArray();

        Assert.Equal(palettes.Length, palettes.Select(palette => palette.Page).Distinct().Count());
        Assert.Equal(palettes.Length, palettes.Select(palette => palette.Header).Distinct().Count());
        Assert.Equal(palettes.Length, palettes.Select(palette => palette.Hover).Distinct().Count());
    }

    [Fact]
    public void For_Oled_UsesTrueBlackPageAndCards()
    {
        var palette = AppearancePalette.For(ThemeVariant.OledDark);

        Assert.Equal(0u, palette.Page);
        Assert.Equal(0u, palette.Card);
    }

    [Theory]
    [InlineData(ThemeVariant.StandardLight)]
    [InlineData(ThemeVariant.WarmLight)]
    [InlineData(ThemeVariant.StandardDark)]
    [InlineData(ThemeVariant.OledDark)]
    [InlineData(ThemeVariant.ColorfulLight)]
    [InlineData(ThemeVariant.ColorfulDark)]
    public void AlternateRow_IsSubtleAndDistinctFromCardAndHover(ThemeVariant theme)
    {
        var palette = AppearancePalette.For(theme);

        Assert.NotEqual(palette.Card, palette.AlternateRow);
        Assert.NotEqual(palette.Hover, palette.AlternateRow);
        foreach (var shift in new[] { 0, 8, 16 })
        {
            var difference = Math.Abs((int)((palette.Card >> shift) & 255)
                - (int)((palette.AlternateRow >> shift) & 255));
            Assert.InRange(difference, 0, 32);
        }
    }

    [Theory]
    [InlineData(ThemeVariant.ColorfulLight)]
    [InlineData(ThemeVariant.ColorfulDark)]
    public void ColorfulSurfaces_HaveReadableTextContrast(ThemeVariant theme)
    {
        var palette = AppearancePalette.For(theme);
        foreach (var color in new[] { palette.Page, palette.Header, palette.Card, palette.Control,
                     palette.Hover, palette.Pressed, palette.AlternateRow })
        {
            static double Linear(uint channel)
            {
                var value = channel / 255.0;
                return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
            }
            var luminance = 0.2126 * Linear((color >> 16) & 255)
                + 0.7152 * Linear((color >> 8) & 255) + 0.0722 * Linear(color & 255);
            var contrast = palette.IsDark ? 1.05 / (luminance + 0.05) : (luminance + 0.05) / 0.05;
            Assert.True(contrast >= 7, $"Surface {color:X6} has primary text contrast {contrast:F2}:1.");
        }
    }

    [Theory]
    [InlineData(ThemeVariant.StandardLight, 0xF5F7FAu)]
    [InlineData(ThemeVariant.WarmLight, 0xFFF5E7u)]
    [InlineData(ThemeVariant.StandardDark, 0x22262Du)]
    [InlineData(ThemeVariant.OledDark, 0x101010u)]
    public void AlternateRow_IsMoreDistinctThanInitialPreview(ThemeVariant theme, uint initialPreview)
    {
        var palette = AppearancePalette.For(theme);
        var channels = new[] { 0, 8, 16 };
        int Distance(uint color) => channels.Sum(shift =>
            Math.Abs((int)((palette.Card >> shift) & 255) - (int)((color >> shift) & 255)));

        Assert.True(Distance(palette.AlternateRow) > Distance(initialPreview));
    }
}
