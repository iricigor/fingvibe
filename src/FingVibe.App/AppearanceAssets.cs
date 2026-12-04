using Microsoft.Win32;

namespace FingVibe.App;

internal static class AppearanceAssets
{
    // UI review never touches the user's saved image: it uses the isolated store's folder or a temporary one.
    public static string CustomHeaderPath => Path.Combine(
        Environment.GetEnvironmentVariable("FINGVIBE_UI_REVIEW_APPEARANCE") is { Length: > 0 } review
            ? Path.GetDirectoryName(Path.GetFullPath(review))!
            : Environment.GetEnvironmentVariable("FINGVIBE_UI_REVIEW") == "1"
                ? Path.Combine(Path.GetTempPath(), "FingVibe-ui-review")
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FingVibe"),
        "appearance-header.image");

    public static string HeaderPath(string id) => id switch
    {
        "architecture" => Path.Combine(AppContext.BaseDirectory, "Assets", "Header", "NetworkArchitecture.png"),
        "nodes" => Path.Combine(AppContext.BaseDirectory, "Assets", "Header", "NetworkNodes.png"),
        "circuits" => Path.Combine(AppContext.BaseDirectory, "Assets", "Header", "CircuitLines.png"),
        "custom" => CustomHeaderPath,
        _ => throw new ArgumentOutOfRangeException(nameof(id))
    };

    public static bool IsFontAvailable(string family)
    {
        if (family == "Default") return true;
        const string key = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Fonts";
        using var machine = Registry.LocalMachine.OpenSubKey(key);
        using var user = Registry.CurrentUser.OpenSubKey(key);
        return (machine?.GetValueNames() ?? []).Concat(user?.GetValueNames() ?? [])
            .Any(name => name.Equals(family, StringComparison.OrdinalIgnoreCase)
                || name.StartsWith(family + " (", StringComparison.OrdinalIgnoreCase));
    }
}
