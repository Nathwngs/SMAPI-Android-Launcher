using Android.App;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Text;
using Android.Util;
using Android.Views;
using Android.Widget;
using ModAnalyzer;
using System;
using System.Collections.Generic;
using Orientation = Android.Widget.Orientation;

namespace Launcher.UI;

/// <summary>
/// Displays dependency and Content Patcher conflict issues with one-tap Auto-Fix actions
/// (enable disabled dependency or disable broken/conflicting mod).
/// </summary>
internal sealed class ModHealthDialog : Dialog
{
    const int MaxListHeightDp = 380;

    readonly Action<string, bool> _onSetModEnabled;

    public ModHealthDialog(
        Activity activity,
        string dialogTitle,
        IReadOnlyList<ModIssue> issues,
        Action<string, bool> onSetModEnabled,
        Action onDisableAllBroken = null) : base(activity)
    {
        _onSetModEnabled = onSetModEnabled;

        RequestWindowFeature((int)WindowFeatures.NoTitle);
        Window?.SetBackgroundDrawable(new ColorDrawable(Color.Transparent));

        int errors = 0;
        int warnings = 0;
        var brokenFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var issue in issues)
        {
            if (issue.Severity == IssueSeverity.Error)
            {
                errors++;
                if (!string.IsNullOrEmpty(issue.ModFolderPath))
                    brokenFolders.Add(issue.ModFolderPath);
            }
            else
            {
                warnings++;
            }
        }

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

        var title = new TextView(activity) { Text = dialogTitle };
        title.SetTextSize(ComplexUnitType.Sp, 18);
        title.SetTextColor(LauncherTheme.Parse(LauncherTheme.TextPrimaryHex));
        title.SetTypeface(LauncherTheme.TitleTypeface, TypefaceStyle.Normal);
        card.AddView(title);

        var subtitle = new TextView(activity)
        {
            Text = FormatCounts(errors, warnings)
        };
        subtitle.SetTextSize(ComplexUnitType.Sp, 12);
        subtitle.SetTextColor(LauncherTheme.Parse(
            errors > 0 ? LauncherTheme.StatusErrorTextHex : LauncherTheme.WarningTextHex));
        subtitle.SetPadding(0, UI.Dp(activity, 4), 0, 0);
        card.AddView(subtitle);

        var list = CreateIssueList(activity, issues);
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
        footer.SetGravity(GravityFlags.CenterVertical);
        footer.SetPadding(0, UI.Dp(activity, 8), 0, 0);

        if (onDisableAllBroken is not null && brokenFolders.Count > 0)
        {
            var safeMode = CreateActionButton(
                activity,
                LauncherLanguage.T(
                    $"Safe Mode: Disable Broken ({brokenFolders.Count})",
                    $"Safe Mode: ปิดม็อดพังทั้งหมด ({brokenFolders.Count})"),
                LauncherTheme.StatusErrorTextHex,
                LauncherTheme.StatusErrorBackgroundHex,
                () =>
                {
                    Dismiss();
                    onDisableAllBroken();
                });
            footer.AddView(safeMode, new LinearLayout.LayoutParams(
                0, ViewGroup.LayoutParams.WrapContent, 1f)
            { RightMargin = UI.Dp(activity, 8) });
        }
        else
        {
            footer.SetGravity(GravityFlags.End);
        }

        footer.AddView(close);
        card.AddView(footer, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        SetContentView(root);
        SetCancelable(true);
        SetCanceledOnTouchOutside(true);
    }

    LinearLayout CreateIssueList(Activity activity, IReadOnlyList<ModIssue> issues)
    {
        var list = new LinearLayout(activity) { Orientation = Orientation.Vertical };
        for (int i = 0; i < issues.Count; i++)
        {
            var item = CreateIssueCard(activity, issues[i]);
            var lp = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
            if (i > 0)
                lp.TopMargin = UI.Dp(activity, 10);
            list.AddView(item, lp);
        }
        return list;
    }

    LinearLayout CreateIssueCard(Activity activity, ModIssue issue)
    {
        bool isError = issue.Severity == IssueSeverity.Error;
        string accentHex = isError ? LauncherTheme.StatusErrorTextHex : LauncherTheme.WarningTextHex;
        string badgeBgHex = isError ? LauncherTheme.StatusErrorBackgroundHex : LauncherTheme.SurfaceVariantHex;

        var box = new LinearLayout(activity) { Orientation = Orientation.Vertical };
        box.SetPadding(UI.Dp(activity, 12), UI.Dp(activity, 10),
                       UI.Dp(activity, 12), UI.Dp(activity, 10));
        box.Background = LauncherTheme.CreateSurfaceDrawable(
            activity, LauncherTheme.SurfaceVariantHex, LauncherTheme.ChipRadiusDp,
            isError ? LauncherTheme.StatusErrorTextHex : LauncherTheme.DividerHex);

        // Header: severity pill + mod name
        var header = new LinearLayout(activity) { Orientation = Orientation.Horizontal };
        header.SetGravity(GravityFlags.CenterVertical);

        var pill = new TextView(activity)
        {
            Text = isError ? "ERROR" : "WARN",
            Gravity = GravityFlags.Center
        };
        pill.SetTextSize(ComplexUnitType.Sp, 10);
        pill.SetTypeface(LauncherTheme.TitleTypeface, TypefaceStyle.Bold);
        pill.SetTextColor(LauncherTheme.Parse(accentHex));
        pill.SetPadding(UI.Dp(activity, 6), UI.Dp(activity, 2),
                        UI.Dp(activity, 6), UI.Dp(activity, 2));
        pill.Background = LauncherTheme.CreateSurfaceDrawable(activity, badgeBgHex, 6);
        header.AddView(pill);

        var modName = new TextView(activity) { Text = issue.ModName };
        modName.SetTextSize(ComplexUnitType.Sp, 14);
        modName.SetTypeface(LauncherTheme.TitleTypeface, TypefaceStyle.Normal);
        modName.SetTextColor(LauncherTheme.Parse(LauncherTheme.TextPrimaryHex));
        modName.SetSingleLine(true);
        modName.Ellipsize = TextUtils.TruncateAt.End;
        header.AddView(modName, new LinearLayout.LayoutParams(
            0, ViewGroup.LayoutParams.WrapContent, 1f)
        { LeftMargin = UI.Dp(activity, 8) });
        box.AddView(header);

        // Detail message
        var msg = new TextView(activity) { Text = LauncherLanguage.FormatIssueMessage(issue) };
        msg.SetTextSize(ComplexUnitType.Sp, 12);
        msg.SetTextColor(LauncherTheme.Parse(LauncherTheme.TextSecondaryHex));
        msg.SetLineSpacing(0, 1.15f);
        msg.SetPadding(0, UI.Dp(activity, 6), 0, 0);
        box.AddView(msg);

        // Auto-Fix buttons
        var actions = CreateFixButtons(activity, issue);
        if (actions is not null)
        {
            box.AddView(actions, new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
            { TopMargin = UI.Dp(activity, 8) });
        }

        return box;
    }

    View CreateFixButtons(Activity activity, ModIssue issue)
    {
        if (issue.SuggestedFix == SuggestedFixKind.None)
            return null;

        var row = new LinearLayout(activity) { Orientation = Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);

        bool isConflict = issue.Kind is IssueKind.HardAssetConflict
            or IssueKind.AssetOverlapConflict
            or IssueKind.DataKeyConflict;

        if (issue.SuggestedFix == SuggestedFixKind.EnableRelatedMod
            && !string.IsNullOrEmpty(issue.RelatedModFolderPath))
        {
            string label = string.IsNullOrEmpty(issue.RelatedModName)
                ? LauncherLanguage.T("Enable dependency", "เปิดม็อดแม่")
                : LauncherLanguage.T($"Enable {issue.RelatedModName}", $"เปิด {issue.RelatedModName}");
            row.AddView(CreateActionButton(
                activity, label,
                LauncherTheme.StatusOkTextHex, LauncherTheme.StatusOkBackgroundHex,
                () => TriggerFix(issue.RelatedModFolderPath, true)));
            return row;
        }

        if (isConflict && !string.IsNullOrEmpty(issue.RelatedModFolderPath))
        {
            var disableA = CreateActionButton(
                activity,
                LauncherLanguage.T($"Disable {ShortName(issue.ModName)}", $"ปิด {ShortName(issue.ModName)}"),
                LauncherTheme.StatusErrorTextHex, LauncherTheme.StatusErrorBackgroundHex,
                () => TriggerFix(issue.ModFolderPath, false));
            var lpA = new LinearLayout.LayoutParams(
                0, ViewGroup.LayoutParams.WrapContent, 1f)
            { RightMargin = UI.Dp(activity, 6) };
            row.AddView(disableA, lpA);

            var disableB = CreateActionButton(
                activity,
                LauncherLanguage.T($"Disable {ShortName(issue.RelatedModName)}", $"ปิด {ShortName(issue.RelatedModName)}"),
                LauncherTheme.StatusErrorTextHex, LauncherTheme.StatusErrorBackgroundHex,
                () => TriggerFix(issue.RelatedModFolderPath, false));
            var lpB = new LinearLayout.LayoutParams(
                0, ViewGroup.LayoutParams.WrapContent, 1f);
            row.AddView(disableB, lpB);
            return row;
        }

        if (issue.SuggestedFix == SuggestedFixKind.DisableThisMod
            && !string.IsNullOrEmpty(issue.ModFolderPath))
        {
            row.AddView(CreateActionButton(
                activity,
                LauncherLanguage.T($"Disable {ShortName(issue.ModName)}", $"ปิด {ShortName(issue.ModName)}"),
                LauncherTheme.StatusErrorTextHex, LauncherTheme.StatusErrorBackgroundHex,
                () => TriggerFix(issue.ModFolderPath, false)));
            return row;
        }

        return null;
    }

    TextView CreateActionButton(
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

    void TriggerFix(string folderPath, bool enable)
    {
        Dismiss();
        _onSetModEnabled?.Invoke(folderPath, enable);
    }

    static string ShortName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "mod";
        return name.Length <= 18 ? name : name.Substring(0, 17) + "…";
    }

    public static string FormatCounts(int errors, int warnings)
    {
        if (LauncherLanguage.IsThai)
        {
            if (errors > 0 && warnings > 0)
                return $"{errors} ข้อผิดพลาด · {warnings} คำเตือน";
            if (errors > 0)
                return $"{errors} ข้อผิดพลาด";
            if (warnings > 0)
                return $"{warnings} คำเตือน";
            return "ไม่พบปัญหา";
        }

        if (errors > 0 && warnings > 0)
            return $"{Count(errors, "error")} · {Count(warnings, "warning")}";
        if (errors > 0)
            return Count(errors, "error");
        if (warnings > 0)
            return Count(warnings, "warning");
        return "No issues";
    }

    static string Count(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";

    public override void Show()
    {
        base.Show();
        Window?.SetLayout(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
        Window?.SetDimAmount(0.6f);
    }
}
