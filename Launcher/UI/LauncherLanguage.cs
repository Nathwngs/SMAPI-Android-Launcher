using ModAnalyzer;
using System;
using Xamarin.Essentials;

namespace Launcher.UI;

/// <summary>
/// ภาษาของ UI และข้อความวิเคราะห์ (Auto ตามภาษาเครื่อง / English / ไทย)
/// เปลี่ยนภาษาแล้ว recreate activity เช่นเดียวกับ LauncherTheme
/// </summary>
internal static class LauncherLanguage
{
    const string PrefKey = "launcher_language";

    public const int Auto = 0;
    public const int English = 1;
    public const int Thai = 2;

    public static int CurrentMode { get; private set; } = Auto;
    public static bool IsThai { get; private set; }

    public static void Load() => Apply(Preferences.Get(PrefKey, Auto));

    public static void Set(int mode)
    {
        Preferences.Set(PrefKey, mode);
        Apply(mode);
    }

    static void Apply(int mode)
    {
        CurrentMode = mode is English or Thai ? mode : Auto;
        if (CurrentMode == Thai)
        {
            IsThai = true;
            return;
        }
        if (CurrentMode == English)
        {
            IsThai = false;
            return;
        }

        try
        {
            string lang = Java.Util.Locale.Default?.Language ?? "";
            IsThai = string.Equals(lang, "th", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            IsThai = false;
        }
    }

    public static string T(string en, string th) => IsThai ? th : en;

    public static string FormatIssueMessage(ModIssue issue)
    {
        if (!IsThai)
            return issue.Message;

        return issue.Kind switch
        {
            IssueKind.InvalidManifest => "ไฟล์ manifest.json พังหรือไม่ครบ (เปิดแก้ใน JSON Editor หรือลงม็อดใหม่)",
            IssueKind.DuplicateUniqueId => $"พบรหัสม็อดซ้ำ '{issue.ModUniqueId}' (ซ้ำกับ '{issue.RelatedModName ?? "อีกโฟลเดอร์"}') ควรปิดหรือลบออกหนึ่งตัว",
            IssueKind.MissingEntryDll => "ไม่พบไฟล์ .dll หลักของม็อด อาจแตกไฟล์ไม่ครบหรือโหลดไฟล์ซอร์สโค้ดมาผิดชุด",
            IssueKind.MissingDependency => $"ขาดม็อดบังคับ '{issue.RelatedModUniqueId}' ต้องติดตั้งม็อดนี้ก่อนจึงจะทำงานได้",
            IssueKind.DisabledDependency => $"ม็อดแม่ '{issue.RelatedModName ?? issue.RelatedModUniqueId}' ถูกปิดอยู่ กดเปิดเพื่อใช้งานได้ทันที",
            IssueKind.OutdatedDependency => $"ม็อดแม่ '{issue.RelatedModName ?? issue.RelatedModUniqueId}' เวอร์ชันเก่าเกินไป ต้องอัปเดตให้ใหม่กว่านี้",
            IssueKind.IncompatibleSmapiVersion => "ม็อดนี้ต้องการ SMAPI เวอร์ชันใหม่กว่าที่ติดตั้งอยู่",
            IssueKind.IncompatibleGameVersion => "ม็อดนี้ต้องการตัวเกม Stardew Valley เวอร์ชันใหม่กว่าที่ติดตั้งอยู่",
            IssueKind.HardAssetConflict => $"ชนแรงกับ '{issue.RelatedModName}': ทั้งคู่สั่ง Load ทับไฟล์ '{issue.TargetAsset}' เดียวกัน",
            IssueKind.AssetOverlapConflict => $"อาจทับกันกับ '{issue.RelatedModName}': ทั้งคู่แก้ไขไฟล์ภาพ/แผนที่ '{issue.TargetAsset}' เดียวกัน",
            IssueKind.DataKeyConflict => $"แก้ไขข้อมูลซ้ำกันกับ '{issue.RelatedModName}' ที่ '{issue.TargetAsset}'",
            _ => issue.Message
        };
    }

    public static (string Title, string Summary, string Action) FormatDiagnosis(LogDiagnosis diag)
    {
        if (!IsThai)
            return (diag.Title, diag.Summary, diag.SuggestedAction);

        return diag.Category switch
        {
            LogDiagnosisCategory.OutOfMemory => (
                "หน่วยความจำเต็ม (RAM เต็ม)",
                "มือถือมี RAM ไม่พอระหว่างโหลดภาพหรือม็อดขนาดใหญ่",
                "ปิดม็อดใหญ่หรือแพ็กภาพความละเอียดสูง แล้วปิดแอปอื่นที่เปิดค้างไว้"),

            LogDiagnosisCategory.StoragePermission => (
                "ติดสิทธิ์การเข้าถึงไฟล์ของ Android",
                "ระบบ Android บล็อกการอ่านหรือเขียนไฟล์/โฟลเดอร์",
                "ลงม็อดผ่านปุ่ม + Add ใน Launcher แทนการก๊อปวางเองใน Android/data"),

            LogDiagnosisCategory.VersionMismatch => (
                "เวอร์ชันม็อดไม่ตรงกับเกมหรือ SMAPI",
                "ม็อดนี้เขียนมาสำหรับ Stardew Valley / SMAPI รุ่นอื่น หรือยังไม่มีพอร์ตมือถือ",
                "อัปเดตม็อดหรือ SMAPI ให้ตรงรุ่น หรือปิดม็อดนี้ไว้ก่อน"),

            LogDiagnosisCategory.HarmonyOrMobileIncompat => (
                "Harmony Patch พัง / ม็อดไม่รองรับมือถือ",
                "ม็อด C# นี้แพตช์โค้ดเกมบน Android ARM64 ไม่สำเร็จ หรือชนกับม็อด C# ตัวอื่น",
                "ตรวจสอบว่ามีตัวพอร์ตสำหรับ Android หรือไม่ หากไม่มีให้ปิดม็อดนี้"),

            LogDiagnosisCategory.InvalidJson => (
                "ไฟล์ JSON ผิดรูปแบบ",
                "ไฟล์ manifest.json, content.json หรือ config.json มีจุดสะกดผิด (เช่น ลืมเครื่องหมายจุลภาคหรือปีกกา)",
                "เข้าไปแก้ใน Mod JSON Editor หรือลบแล้วลงม็อดใหม่จากไฟล์ต้นฉบับ"),

            LogDiagnosisCategory.SkippedOrMissingDependency => (
                "SMAPI ข้ามม็อดเพราะขาดม็อดที่จำเป็น",
                "ม็อดบางตัวไม่ถูกโหลดเพราะขาดม็อดแม่ ม็อดแม่ถูกปิด หรือเวอร์ชันเก่าเกินไป",
                "ไปที่แท็บ ม็อด แล้วกดแบนเนอร์แจ้งเตือนเพื่อแก้หรือเปิดม็อดแม่ได้ทันที"),

            LogDiagnosisCategory.StorageIoOrDiskFull => (
                "พื้นที่จัดเก็บเต็มหรืออ่าน/เขียนไฟล์ไม่ได้",
                "พื้นที่หน่วยความจำเครื่องเต็มหรือไฟล์ถูกล็อกขณะอ่านเขียน",
                "เคลียร์พื้นที่ว่างในเครื่องแล้วเปิด Launcher ใหม่"),

            LogDiagnosisCategory.MissingFileOrAsset => (
                "ไม่พบไฟล์ รูปภาพ หรือ DLL ของม็อด",
                "ม็อดหาไฟล์ที่ต้องใช้ไม่เจอ (มักเกิดจากแตกไฟล์ไม่ครบหรือโฟลเดอร์ซ้อนผิดชั้น)",
                "ลบม็อดนี้ออกแล้วติดตั้งใหม่จากไฟล์ .zip / .rar / .7z ต้นฉบับ"),

            _ => (
                "ม็อดทำงานผิดพลาดขณะเล่น (Runtime Error)",
                "ม็อดเกิดข้อผิดพลาดระหว่างรันเกม (ค่าว่างผิดปกติหรือสถานะไม่รองรับ)",
                "ลองอัปเดตม็อด รีเซ็ต config.json หรือปิดม็อดนี้ถ้าเกมค้าง/เด้ง")
        };
    }

    public static (string Title, string Explanation, string Action) FormatCrash(ProcessCrashSummary crash)
    {
        if (!IsThai)
            return (crash.Title, crash.Explanation, crash.SuggestedAction);

        string ramNote = crash.MemoryMb > 0 ? $" (ใช้ RAM ~{crash.MemoryMb:N0} MB)" : "";
        return crash.Kind switch
        {
            CrashExitKind.LowMemoryOom => (
                $"Android สั่งปิดเกม: RAM เต็ม{ramNote}",
                "ระบบจัดการหน่วยความจำของ Android สั่งปิดเกมเงียบๆ เพราะ RAM เต็ม กรณีนี้จะไม่มีบรรทัด Error สีแดงใน SMAPI-latest.txt",
                "ปิดม็อดใหญ่หรือแพ็กภาพหนักๆ ปิดแอปพื้นหลัง และตั้งค่าแบตเตอรี่ของ SMAPI Launcher เป็น ไม่จำกัด (Unrestricted)"),

            CrashExitKind.NativeCrash => (
                $"รันไทม์เกมแครชเงียบ (Native Crash){ramNote}",
                "ตัวรันไทม์ Mono/Android หยุดทำงานกะทันหันก่อนที่ SMAPI จะเขียนไฟล์ Log ได้ทัน",
                "ตรวจหาม็อด C#/Harmony ที่ไม่รองรับมือถือ ลองล้าง .smapi/rewrite-cache หรือปิดม็อดที่เพิ่งลงล่าสุด"),

            CrashExitKind.AnrFreeze => (
                "Android สั่งปิดเกม: แอปไม่ตอบสนอง (ANR)",
                "เกมค้างนานเกินกำหนดจนระบบ Android บังคับปิดแอป",
                "หลีกเลี่ยงการแตะหน้าจอระหว่างกำลังโหลดม็อด และตั้งค่าแบตเตอรี่ของ Launcher เป็น ไม่จำกัด"),

            CrashExitKind.AppCrash => (
                "แอปหยุดทำงานกะทันหัน (Unhandled Crash)",
                "Launcher หรือตัวเกมจบการทำงานจากข้อผิดพลาดที่ไม่ได้ดักจับ",
                "ดูคำอธิบาย Error ด้านล่าง หรือกดแชร์ Log ไปที่ smapi.io/log เพื่อตรวจละเอียด"),

            _ => (
                $"ถูกระบบประหยัดแบต Android สั่งปิด{ramNote}",
                "Android สั่งปิดโปรเซสเพราะจำกัดการใช้แบตเตอรี่/ทรัพยากรในพื้นหลัง",
                "เข้าไปที่ ตั้งค่ามือถือ > แอป > SMAPI Launcher > แบตเตอรี่ แล้วเลือก ไม่จำกัด (Unrestricted)")
        };
    }
}
