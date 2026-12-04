using FingVibe.Core.Models;
using FingVibe.Core.Storage;
using Xunit;

namespace FingVibe.Core.Tests;

public sealed class AppearanceSettingsStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_directory, "appearance.json");

    [Fact]
    public void Load_MissingFile_ReturnsDefaults()
    {
        Assert.Equal(new AppearanceSettings(), new AppearanceSettingsStore(FilePath).Load());
    }

    [Theory]
    [InlineData(ThemeVariant.StandardLight)]
    [InlineData(ThemeVariant.StandardDark)]
    public void Load_MissingFile_UsesSystemThemeWithoutSaving(ThemeVariant systemTheme)
    {
        Assert.Equal(new AppearanceSettings(Theme: systemTheme),
            new AppearanceSettingsStore(FilePath).Load(systemTheme));
        Assert.False(File.Exists(FilePath));
    }

    [Fact]
    public void SaveAndLoad_PreservesEveryBackdropAndTheme()
    {
        foreach (var backdrop in Enum.GetValues<WindowBackdrop>())
        {
            foreach (var theme in Enum.GetValues<ThemeVariant>())
            {
                var settings = new AppearanceSettings(backdrop, theme);
                new AppearanceSettingsStore(FilePath).Save(settings);

                Assert.Equal(settings, new AppearanceSettingsStore(FilePath).Load());
                Assert.Equal(settings, new AppearanceSettingsStore(FilePath).Load(ThemeVariant.StandardLight));
                Assert.Equal(settings, new AppearanceSettingsStore(FilePath).Load(ThemeVariant.StandardDark));
                Assert.Single(Directory.GetFiles(_directory));
            }
        }
    }

    [Theory]
    [InlineData("StandardLight", 0, ThemeVariant.StandardLight)]
    [InlineData("WarmLight", 1, ThemeVariant.WarmLight)]
    [InlineData("StandardDark", 2, ThemeVariant.StandardDark)]
    [InlineData("OledDark", 3, ThemeVariant.OledDark)]
    public void Load_ExistingThemeValues_RemainCompatible(string name, int number, ThemeVariant expected)
    {
        Directory.CreateDirectory(_directory);
        foreach (var value in new[] { $"\"{name}\"", number.ToString(System.Globalization.CultureInfo.InvariantCulture) })
        {
            var json = $"{{\"backdrop\":\"Acrylic\",\"theme\":{value}}}";
            File.WriteAllText(FilePath, json);

            Assert.Equal(new AppearanceSettings(WindowBackdrop.Acrylic, expected),
                new AppearanceSettingsStore(FilePath).Load());
            Assert.Equal(json, File.ReadAllText(FilePath));
        }
    }

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("{\"backdrop\":\"FutureMaterial\",\"theme\":\"FutureTheme\"}")]
    public void Load_InvalidDocument_ReturnsDefaults(string json)
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(FilePath, json);

        Assert.Equal(new AppearanceSettings(), new AppearanceSettingsStore(FilePath).Load());
        Assert.Equal(new AppearanceSettings(Theme: ThemeVariant.StandardDark),
            new AppearanceSettingsStore(FilePath).Load(ThemeVariant.StandardDark));
        Assert.Equal(json, File.ReadAllText(FilePath));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"backdrop\":\"Mica\"}")]
    [InlineData("{\"backdrop\":\"Mica\",\"theme\":null}")]
    [InlineData("{\"backdrop\":\"Mica\",\"theme\":99}")]
    public void Load_MissingOrInvalidTheme_UsesSystemThemeAndPreservesBackdrop(string json)
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(FilePath, json);
        var backdrop = json == "{}" ? WindowBackdrop.Solid : WindowBackdrop.Mica;

        foreach (var systemTheme in new[] { ThemeVariant.StandardLight, ThemeVariant.StandardDark })
        {
            Assert.Equal(new AppearanceSettings(backdrop, systemTheme),
                new AppearanceSettingsStore(FilePath).Load(systemTheme));
        }

        Assert.Equal(json, File.ReadAllText(FilePath));
    }

    [Fact]
    public void SaveAndLoad_IndependentChoicesSurviveModeChanges()
    {
        var store = new AppearanceSettingsStore(FilePath);
        foreach (var color in AppearanceChoices.Colors)
        foreach (var image in AppearanceChoices.HeaderImages)
        {
            var settings = new AppearanceSettings(WindowBackdrop.MicaAlt, ThemeVariant.StandardLight,
                color.Id, 0x123456, image, "Verdana");
            store.Save(settings);
            Assert.Equal(settings, store.Load());
            var dark = AppearanceModes.WithMode(store.Load(), dark: true);
            Assert.Equal(settings with { Theme = ThemeVariant.StandardDark }, dark);
            store.Save(dark);
            Assert.Equal(settings, AppearanceModes.WithMode(store.Load(), dark: false));
        }
    }

    [Fact]
    public void Load_InvalidNewFields_DoesNotDiscardValidLegacyChoices()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(FilePath, """
            {"theme":"WarmLight","backdrop":"Acrylic","colorPreset":"future",
             "customColor":4294967295,"headerImage":"outside","font":"Unknown"}
            """);
        Assert.Equal(new AppearanceSettings(WindowBackdrop.Acrylic, ThemeVariant.WarmLight),
            new AppearanceSettingsStore(FilePath).Load());
    }

    [Fact]
    public void Save_InvalidNewPreference_DoesNotOverwriteSavedChoices()
    {
        var store = new AppearanceSettingsStore(FilePath);
        var settings = new AppearanceSettings(ColorPreset: "plain", HeaderImage: "none", Font: "Arial");
        store.Save(settings);
        foreach (var invalid in new[]
        {
            settings with { ColorPreset = "unknown" }, settings with { CustomColor = 0x1000000 },
            settings with { HeaderImage = @"..\secret.png" }, settings with { Font = "Unknown" }
        })
            Assert.Throws<ArgumentException>(() => store.Save(invalid));
        Assert.Equal(settings, store.Load());
    }

    [Fact]
    public void Load_InvalidDefaultTheme_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new AppearanceSettingsStore(FilePath).Load((ThemeVariant)99));
    }

    [Fact]
    public void Load_UnknownNumericValue_DefaultsOnlyInvalidPreference()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(FilePath, "{\"backdrop\":99,\"theme\":\"OledDark\"}");

        Assert.Equal(new AppearanceSettings(WindowBackdrop.Solid, ThemeVariant.OledDark),
            new AppearanceSettingsStore(FilePath).Load());
    }

    [Fact]
    public void Save_InvalidPreference_DoesNotOverwritePreviousSettings()
    {
        var store = new AppearanceSettingsStore(FilePath);
        var settings = new AppearanceSettings(WindowBackdrop.Acrylic, ThemeVariant.WarmLight);
        store.Save(settings);

        Assert.Throws<ArgumentException>(() => store.Save(settings with { Theme = (ThemeVariant)99 }));
        Assert.Equal(settings, store.Load());
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
