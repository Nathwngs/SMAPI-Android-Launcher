using Android.Content;
using Android.Content.PM;
using Android.Graphics.Drawables;
using Android.OS;
using System;

namespace Launcher.Tool;

/// <summary>
/// ปักหมุด shortcut "Play Game" ที่ home screen: แตะแล้วเปิด launcher พร้อม extra
/// ให้ LauncherActivity กด Play Game เองทันที
/// </summary>
internal static class ShortcutTool
{
    const string PlayGameShortcutId = "play-game";
    const string FilesShortcutId = "smapi-files";

    public static void RequestPlayGameShortcut(Context context) =>
        RequestPinnedShortcut(
            context,
            PlayGameShortcutId,
            "Play Game",
            Resource.Drawable.ic_shortcut,
            AdbExtraTool.CreateStartGameIntent(context));

    public static void RequestFilesShortcut(Context context) =>
        RequestPinnedShortcut(
            context,
            FilesShortcutId,
            "SMAPI Files",
            Resource.Drawable.smapi_icon,
            AdbExtraTool.CreateOpenFilesIntent(context));

    static void RequestPinnedShortcut(
        Context context, string id, string label, int iconResId, Intent intent)
    {
        if (Build.VERSION.SdkInt < BuildVersionCodes.O)
        {
            ToastNotifyTool.Notify("Home screen shortcuts need Android 8.0+");
            return;
        }

        var manager = (ShortcutManager)context.GetSystemService(Context.ShortcutService);

        if (manager.IsRequestPinShortcutSupported is false)
        {
            ToastNotifyTool.Notify("Your launcher does not support home screen shortcuts");
            return;
        }

        var shortcut = new ShortcutInfo.Builder(context, id)
            .SetShortLabel(label)
            .SetLongLabel(label)
            .SetIcon(Icon.CreateWithResource(context, iconResId))
            .SetIntent(intent)
            .Build();

        try
        {
            manager.RequestPinShortcut(shortcut, null);
        }
        catch (Exception ex)
        {
            ToastNotifyTool.Notify("Cannot create shortcut: " + ex.Message);
        }
    }
}
