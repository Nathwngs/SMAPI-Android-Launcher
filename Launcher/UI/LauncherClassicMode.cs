using Xamarin.Essentials;

namespace Launcher.UI;

/// <summary>
/// Classic Mode disables the extra pre-launch analyzers and diagnosis banners
/// so the launcher behaves like stock upstream without uninstalling.
/// </summary>
internal static class LauncherClassicMode
{
    const string PrefKey = "launcher_classic_mode";

    public static bool IsEnabled { get; private set; }

    public static void Load() => IsEnabled = Preferences.Get(PrefKey, false);

    public static void Set(bool enabled)
    {
        Preferences.Set(PrefKey, enabled);
        IsEnabled = enabled;
    }
}
