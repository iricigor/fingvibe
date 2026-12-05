using FingVibe.App.Views;
using FingVibe.Core.Models;
using Xunit;

namespace FingVibe.Core.Tests;

public sealed class SettingsPresentationTests
{
    [Theory]
    [InlineData(ThemeVariant.WarmLight, WindowBackdrop.MicaAlt, "Light mode", "Warm theme", "Mica Alt backdrop")]
    [InlineData(ThemeVariant.OledDark, WindowBackdrop.Solid, "Dark mode", "True Black (OLED) theme", "No backdrop")]
    [InlineData(ThemeVariant.ColorfulDark, WindowBackdrop.ThinAcrylic, "Dark mode", "Colorful theme", "Thin Acrylic backdrop")]
    public void AppearanceSummary_ReflectsSelectionAndMaterialLimits(
        ThemeVariant theme, WindowBackdrop backdrop, string modeText, string themeText, string backdropText)
    {
        const string material = "High contrast is active; Windows system colors are used instead of materials.";
        var summary = SettingsPresentation.AppearanceSummary(new(backdrop, theme), material);
        Assert.Contains(modeText, summary);
        Assert.Contains(themeText, summary);
        Assert.Contains(backdropText, summary);
        Assert.EndsWith(material, summary);
    }

    [Fact]
    public void PlainColorNameFollowsTheModeWithoutChangingTheSavedPreset()
    {
        var settings = new AppearanceSettings(ColorPreset: "plain", Theme: ThemeVariant.StandardLight);
        var plain = AppearanceChoices.Colors.Single(choice => choice.Id == "plain");
        Assert.Equal("Plain white", plain.DisplayName(settings.Theme));
        Assert.Contains("Plain white theme", SettingsPresentation.AppearanceSummary(settings, null));
        var dark = AppearanceModes.WithMode(settings, dark: true);
        Assert.Equal("plain", dark.ColorPreset);
        Assert.Equal("Plain black", plain.DisplayName(dark.Theme));
        Assert.Contains("Plain black theme", SettingsPresentation.AppearanceSummary(dark, null));
        var light = AppearanceModes.WithMode(dark, dark: false);
        Assert.Equal("Plain white", plain.DisplayName(light.Theme));
        Assert.Equal(settings, light);
        Assert.Equal("Rose", AppearanceChoices.Colors.Single(choice => choice.Id == "rose").DisplayName(dark.Theme));
    }

    [Fact]
    public void DevicesSummary_ReflectsBothSwitchesAndVisibleChoices()
    {
        Assert.Equal("Compact rows on \u00b7 Cell hover previews off \u00b7 13 visible columns",
            SettingsPresentation.DevicesSummary(true, false, 13));
        Assert.Equal("Compact rows off \u00b7 Cell hover previews on \u00b7 2 visible columns",
            SettingsPresentation.DevicesSummary(false, true, 2));
    }

    [Theory]
    [InlineData(true, 60, "Scheduled every 1 hour while app is open", false,
        "Scheduled every 1 hour while app is open \u00b7 Network monitoring off")]
    [InlineData(true, 120, null, true, "Scheduled every 2 hours while app is open \u00b7 Network monitoring on")]
    [InlineData(true, 60, "Scheduled scans paused", true, "Scheduled scans paused \u00b7 Network monitoring on")]
    [InlineData(true, 60, "Scheduled scans retrying", false, "Scheduled scans retrying \u00b7 Network monitoring off")]
    [InlineData(false, 60, "Scheduled every 1 hour while app is open", true, "Scheduled scans off \u00b7 Network monitoring on")]
    public void BackgroundSummary_IsOneLineThatNeverShowsPausedOrDisabledScansAsScheduled(
        bool enabled, int interval, string? scheduledState, bool monitoring, string expected) =>
        Assert.Equal(expected, SettingsPresentation.BackgroundSummary(
            new PeriodicScanSettings(enabled, interval), scheduledState, new NetworkMonitorSettings(monitoring)));

    [Theory]
    [InlineData(0, 1)]
    [InlineData(200, 1)]
    [InlineData(415.9, 1)]
    [InlineData(416, 2)]
    [InlineData(631.9, 2)]
    [InlineData(632, 3)]
    [InlineData(1400, 3)]
    public void ColumnCount_UsesMatchingResponsiveThresholds(double width, int expected) =>
        Assert.Equal(expected, SettingsPresentation.ColumnCount(width));

    [Fact]
    public void AppearanceStatus_NormalFeedbackIsOneSentence() =>
        Assert.Equal(
            "Appearance changes apply immediately and save automatically, with material effects depending on Windows transparency settings.",
            SettingsPresentation.AppearanceStatus(null, null));

    [Theory]
    [InlineData(null)]
    [InlineData("High contrast is active; Windows system colors are used instead of materials.")]
    [InlineData("This material is unavailable. A solid background is used; your choice is kept.")]
    public void AppearanceStatus_SaveFailureNeverClaimsSaved(string? material)
    {
        const string error = "Appearance applied, but could not be saved for the next launch.";
        var status = SettingsPresentation.AppearanceStatus(error, material);
        Assert.StartsWith(error, status);
        Assert.DoesNotContain("save automatically", status);
        if (material is not null) Assert.EndsWith(material, status);
        Assert.Equal(error, SettingsPresentation.AppearanceStatus(error, null));
    }

    [Theory]
    [InlineData("High contrast is active; Windows system colors are used instead of materials.")]
    [InlineData("This material is unavailable. A solid background is used; your choice is kept.")]
    public void AppearanceStatus_PreservesMaterialFeedbackWithoutNormalDisclaimer(string material)
    {
        Assert.Equal($"Appearance changes apply immediately and save automatically. {material}",
            SettingsPresentation.AppearanceStatus(null, material));
        Assert.DoesNotContain("transparency settings", SettingsPresentation.AppearanceStatus(null, material));
    }
}
