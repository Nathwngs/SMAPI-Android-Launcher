using Android.Content;

namespace Launcher.Tool;

internal static class AdbExtraTool
{
    private const string EZ_IsClickStartGame = "IsClickStartGame";
    private const string EZ_IsOpenFiles = "IsOpenFiles";

    /// <summary>intent ที่เปิด launcher แล้วกด Play Game อัตโนมัติ (ใช้โดย shortcut บน home screen)</summary>
    public static Intent CreateStartGameIntent(Context context)
    {
        // ShortcutInfo.Builder.SetIntent บังคับ action ไม่ null ("intent's action must be set")
        return new Intent(Intent.ActionMain, null, context, typeof(Launcher.UI.LauncherActivity))
            .PutExtra(EZ_IsClickStartGame, true);
    }

    /// <summary>intent ที่เปิดหน้าต่างไฟล์ SMAPI Launcher ใน DocumentsUI ทันที (ใช้โดย shortcut บน home screen)</summary>
    public static Intent CreateOpenFilesIntent(Context context)
    {
        return new Intent(Intent.ActionMain, null, context, typeof(Launcher.UI.LauncherActivity))
            .PutExtra(EZ_IsOpenFiles, true);
    }

    /// <summary>อ่านแล้วลบ extra: กัน recreate activity (เช่นสลับธีม) แล้ว auto play ซ้ำ</summary>
    public static bool ConsumeIsClickStartGame(Intent intent)
    {
        if (intent.GetBooleanExtra(EZ_IsClickStartGame, false) is false)
            return false;

        intent.RemoveExtra(EZ_IsClickStartGame);
        return true;
    }

    public static bool ConsumeIsOpenFiles(Intent intent)
    {
        if (intent.GetBooleanExtra(EZ_IsOpenFiles, false) is false)
            return false;

        intent.RemoveExtra(EZ_IsOpenFiles);
        return true;
    }
}
