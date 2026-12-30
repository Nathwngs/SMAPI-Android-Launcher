using Android.App;
using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Text;
using Android.Util;
using Android.Views;
using Android.Widget;
using Launcher.Tool;
using ModAnalyzer;
using System;
using System.Collections.Generic;
using Orientation = Android.Widget.Orientation;

namespace Launcher.UI;

/// <summary>
/// Shows mod updates and compatibility warnings returned by smapi.io/api/v3.0/mods,
/// with direct Download links and Disable action for incompatible mods.
/// </summary>
internal sealed class ModUpdatesDialog : Dialog
{
    const int MaxListHeightDp = 400;

    readonly Action<string> _onDisableMod;

    public ModUpdatesDialog(
        Activity activity,
        ModUpdateReport report,
        IReadOnlyList<ModUpdateInfo> items,
        Action<string> onDisableMod) : base(activity)
    {
        _onDisableMod = onDisableMod;

        RequestWindowFeature((int)WindowFeatures.NoTitle);
        Window?.SetBackgroundDrawable(new ColorDrawable(Color.Transparent));

        var root = new FrameLayout(activity);
        root.SetPadding(UI.Dp(activity, 20), UI.Dp(activity, 24),
                        UI.Dp(activity, 20), UI.Dp(activity, 24));

        var card = new LinearLayout(activity) { Orientation = Orientation.Vertical };
        card.Background = LauncherTheme.CreateSurfaceDrawable(
            activity, LauncherTheme.CardBackgroundHex, 20, LauncherTheme.DividerHex);
        card.SetPadding(UI.Dp(activity, 20), UI.Dp(activity, 18),
                        UI.Dp(activity, 20), UI.Dp(activity, 12));
        root.AddView(card, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        var title = new TextView(activity) { Text = LauncherLanguage.T("Mod Updates & Compatibility", "อัปเดตม็อดและความเข้ากันได้") };
        title.SetTextSize(ComplexUnitType.Sp, 18);
        title.SetTextColor(LauncherTheme.Parse(LauncherTheme.TextPrimaryHex));
        title.SetTypeface(LauncherTheme.TitleTypeface, TypefaceStyle.Normal);
        card.AddView(title);

        var subtitle = new TextView(activity)
        {
            Text = FormatSummary(report, items)
        };
        subtitle.SetTextSize(ComplexUnitType.Sp, 12);
        subtitle.SetTextColor(LauncherTheme.Parse(
            report.IncompatibleCount > 0
                ? LauncherTheme.StatusErrorTextHex
                : report.UpdateCount > 0
                    ? LauncherTheme.UpdateButtonHex
                    : LauncherTheme.TextSecondaryHex));
        subtitle.SetPadding(0, UI.Dp(activity, 4), 0, 0);
        card.AddView(subtitle);

        var list = CreateList(activity, items);
        var scroll = new ScrollView(activity) { FillViewport = false };
        scroll.AddView(list, new ScrollView.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        var scrollParams = new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        { TopMargin = UI.Dp(activity, 12) };
        card.AddView(scroll, scrollParams);

        scroll.Post(() =>
        {
            int target = Math.Min(UI.Dp(Context, MaxListHeightDp), list.Height);
            if (target > 0 && scrollParams.Height != target)
            {
                scrollParams.Height = target;
                scroll.LayoutParameters = scrollParams;
            }
        });

        var close = new TextView(activity) { Text = LauncherLanguage.T("Close", "ปิด"), Gravity = GravityFlags.Center };
        close.SetTextSize(ComplexUnitType.Sp, 14);
        close.SetTypeface(LauncherTheme.TitleTypeface, TypefaceStyle.Normal);
        close.SetTextColor(LauncherTheme.Parse(LauncherTheme.AccentHex));
        close.SetPadding(UI.Dp(activity, 20), UI.Dp(activity, 10),
                         UI.Dp(activity, 20), UI.Dp(activity, 10));
        close.SetMinHeight(UI.Dp(activity, 48));
        close.Clickable = true;
        close.Focusable = true;
        close.Background = UI.CreateRippleDrawable(activity, null, LauncherTheme.ChipRadiusDp);
        close.Click += (s, e) => Dismiss();

        var footer = new LinearLayout(activity) { Orientation = Orientation.Horizontal };
        footer.SetGravity(GravityFlags.End);
        footer.SetPadding(0, UI.Dp(activity, 8), 0, 0);
        footer.AddView(close);
        card.AddView(footer, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        SetContentView(root);
        SetCancelable(true);
        SetCanceledOnTouchOutside(true);
    }

    LinearLayout CreateList(Activity activity, IReadOnlyList<ModUpdateInfo> items)
    {
        var list = new LinearLayout(activity) { Orientation = Orientation.Vertical };
        for (int i = 0; i < items.Count; i++)
        {
            var card = CreateItemCard(activity, items[i]);
            var lp = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
            if (i > 0)
                lp.TopMargin = UI.Dp(activity, 10);
            list.AddView(card, lp);
        }
        return list;
    }

    LinearLayout CreateItemCard(Activity activity, ModUpdateInfo item)
    {
        bool isBroken = item.CompatibilityLevel == ModCompatibilityLevel.Incompatible;
        bool isAttention = item.CompatibilityLevel == ModCompatibilityLevel.NeedsAttention;
        string accentHex = isBroken
            ? LauncherTheme.StatusErrorTextHex
            : isAttention
                ? LauncherTheme.WarningTextHex
                : LauncherTheme.UpdateButtonHex;
        string pillText = isBroken
            ? item.CompatibilityStatus.ToUpperInvariant()
            : isAttention
                ? item.CompatibilityStatus.ToUpperInvariant()
                : "UPDATE";

        var box = new LinearLayout(activity) { Orientation = Orientation.Vertical };
        box.SetPadding(UI.Dp(activity, 12), UI.Dp(activity, 10),
                       UI.Dp(activity, 12), UI.Dp(activity, 10));
        box.Background = LauncherTheme.CreateSurfaceDrawable(
            activity, LauncherTheme.SurfaceVariantHex, LauncherTheme.ChipRadiusDp,
            isBroken ? LauncherTheme.StatusErrorTextHex : LauncherTheme.DividerHex);

        // Header: status pill + mod name
        var header = new LinearLayout(activity) { Orientation = Orientation.Horizontal };
        header.SetGravity(GravityFlags.CenterVertical);

        var pill = new TextView(activity) { Text = pillText, Gravity = GravityFlags.Center };
        pill.SetTextSize(ComplexUnitType.Sp, 10);
        pill.SetTypeface(LauncherTheme.TitleTypeface, TypefaceStyle.Bold);
        pill.SetTextColor(LauncherTheme.Parse(isBroken ? accentHex : LauncherTheme.TextOnPrimaryHex));
        pill.SetPadding(UI.Dp(activity, 6), UI.Dp(activity, 2),
                        UI.Dp(activity, 6), UI.Dp(activity, 2));
        pill.Background = LauncherTheme.CreateSurfaceDrawable(
            activity,
            isBroken ? LauncherTheme.StatusErrorBackgroundHex : accentHex,
            6);
        header.AddView(pill);

        var name = new TextView(activity) { Text = item.ModName };
        name.SetTextSize(ComplexUnitType.Sp, 14);
        name.SetTypeface(LauncherTheme.TitleTypeface, TypefaceStyle.Normal);
        name.SetTextColor(LauncherTheme.Parse(LauncherTheme.TextPrimaryHex));
        name.SetSingleLine(true);
        name.Ellipsize = TextUtils.TruncateAt.End;
        header.AddView(name, new LinearLayout.LayoutParams(
            0, ViewGroup.LayoutParams.WrapContent, 1f)
        { LeftMargin = UI.Dp(activity, 8) });
        box.AddView(header);

        // Version details
        string versionLine = item.HasUpdate
            ? LauncherLanguage.T(
                $"Installed: v{item.InstalledVersion ?? "?"}  ->  Latest: v{item.LatestVersion}",
                $"ติดตั้งอยู่: v{item.InstalledVersion ?? "?"}  ->  ล่าสุด: v{item.LatestVersion}")
            : LauncherLanguage.T(
                $"Installed: v{item.InstalledVersion ?? "?"}",
                $"ติดตั้งอยู่: v{item.InstalledVersion ?? "?"}");
        var verView = new TextView(activity) { Text = versionLine };
        verView.SetTextSize(ComplexUnitType.Sp, 12);
        verView.SetTextColor(LauncherTheme.Parse(
            item.HasUpdate ? LauncherTheme.AccentHex : LauncherTheme.TextSecondaryHex));
        verView.SetPadding(0, UI.Dp(activity, 6), 0, 0);
        box.AddView(verView);

        if (!string.IsNullOrWhiteSpace(item.CompatibilitySummary) || !string.IsNullOrWhiteSpace(item.BrokeIn))
        {
            string note = item.CompatibilitySummary ?? "";
            if (!string.IsNullOrWhiteSpace(item.BrokeIn))
                note = string.IsNullOrEmpty(note)
                    ? $"Broke in Stardew Valley {item.BrokeIn}."
                    : $"{note} (Broke in {item.BrokeIn})";

            var noteView = new TextView(activity) { Text = note };
            noteView.SetTextSize(ComplexUnitType.Sp, 12);
            noteView.SetTextColor(LauncherTheme.Parse(LauncherTheme.TextSecondaryHex));
            noteView.SetLineSpacing(0, 1.15f);
            noteView.SetPadding(0, UI.Dp(activity, 4), 0, 0);
            box.AddView(noteView);
        }

        // Action buttons
        bool hasUrl = IsSafeHttpUrl(item.DownloadUrl);
        if (hasUrl || isBroken)
        {
            var actions = new LinearLayout(activity) { Orientation = Orientation.Horizontal };
            actions.SetGravity(GravityFlags.CenterVertical);

            if (hasUrl)
            {
                var dlBtn = CreateActionButton(
                    activity,
                    item.HasUpdate
                        ? LauncherLanguage.T($"Download v{item.LatestVersion}", $"ดาวน์โหลด v{item.LatestVersion}")
                        : LauncherLanguage.T("Open Mod Page", "เปิดหน้าม็อด"),
                    LauncherTheme.StatusOkTextHex,
                    LauncherTheme.StatusOkBackgroundHex,
                    () => OpenUrl(activity, item.DownloadUrl));
                var lp = new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f);
                if (isBroken)
                    lp.RightMargin = UI.Dp(activity, 6);
                actions.AddView(dlBtn, lp);
            }

            if (isBroken && _onDisableMod is not null)
            {
                var disableBtn = CreateActionButton(
                    activity,
                    LauncherLanguage.T("Disable", "ปิดม็อด"),
                    LauncherTheme.StatusErrorTextHex,
                    LauncherTheme.StatusErrorBackgroundHex,
                    () =>
                    {
                        Dismiss();
                        _onDisableMod(item.ModFolderPath);
                    });
                actions.AddView(disableBtn, new LinearLayout.LayoutParams(
                    hasUrl ? ViewGroup.LayoutParams.WrapContent : 0,
                    ViewGroup.LayoutParams.WrapContent,
                    hasUrl ? 0f : 1f));
            }

            box.AddView(actions, new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
            { TopMargin = UI.Dp(activity, 8) });
        }

        return box;
    }

    static TextView CreateActionButton(
        Activity activity, string label, string textHex, string bgHex, Action onClick)
    {
        var btn = new TextView(activity)
        {
            Text = label,
            Gravity = GravityFlags.Center,
            Clickable = true,
            Focusable = true
        };
        btn.SetTextSize(ComplexUnitType.Sp, 12);
        btn.SetTypeface(LauncherTheme.TitleTypeface, TypefaceStyle.Normal);
        btn.SetTextColor(LauncherTheme.Parse(textHex));
        btn.SetSingleLine(true);
        btn.Ellipsize = TextUtils.TruncateAt.End;
        btn.SetMinHeight(UI.Dp(activity, 48));
        btn.SetPadding(UI.Dp(activity, 12), UI.Dp(activity, 8),
                       UI.Dp(activity, 12), UI.Dp(activity, 8));
        btn.Background = UI.CreateRippleDrawable(activity, bgHex, LauncherTheme.ChipRadiusDp, textHex);
        btn.Click += (s, e) => onClick();
        return btn;
    }

    static bool IsSafeHttpUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out Uri parsed)
        && (parsed.Scheme == Uri.UriSchemeHttp || parsed.Scheme == Uri.UriSchemeHttps);

    static void OpenUrl(Activity activity, string url)
    {
        try
        {
            var intent = new Intent(Intent.ActionView, Android.Net.Uri.Parse(url));
            intent.AddFlags(ActivityFlags.NewTask);
            activity.StartActivity(intent);
        }
        catch (Exception ex)
        {
            ToastNotifyTool.Notify("Cannot open link: " + ex.Message);
        }
    }

    public static string FormatSummary(ModUpdateReport report, IReadOnlyList<ModUpdateInfo> items)
    {
        int updates = 0;
        int broken = 0;
        int attention = 0;
        foreach (var item in items)
        {
            if (item.HasUpdate) updates++;
            if (item.CompatibilityLevel == ModCompatibilityLevel.Incompatible) broken++;
            else if (item.CompatibilityLevel == ModCompatibilityLevel.NeedsAttention) attention++;
        }

        var parts = new List<string>();
        if (LauncherLanguage.IsThai)
        {
            if (updates > 0) parts.Add($"มีอัปเดต {updates} ตัว");
            if (broken > 0) parts.Add($"ไม่รองรับ {broken} ตัว");
            if (attention > 0) parts.Add($"หมายเหตุความเข้ากันได้ {attention} ตัว");
            return parts.Count > 0
                ? string.Join(" · ", parts)
                : $"ตรวจแล้ว {report.CheckedModCount} ม็อด · ล่าสุดทั้งหมด";
        }

        if (updates > 0) parts.Add(Count(updates, "update"));
        if (broken > 0) parts.Add($"{broken} incompatible");
        if (attention > 0) parts.Add(Count(attention, "compatibility note"));

        return parts.Count > 0
            ? string.Join(" · ", parts)
            : $"Checked {Count(report.CheckedModCount, "mod")} · all up to date";
    }

    static string Count(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";

    public override void Show()
    {
        base.Show();
        Window?.SetLayout(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
        Window?.SetDimAmount(0.6f);
    }
}
