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
/// Shows plain-language explanations for SMAPI log errors and Android silent crashes (OOM/Native/ANR),
/// with jump-to-mod and crash-dismiss actions.
/// </summary>
internal sealed class LogDiagnosisDialog : Dialog
{
    const int MaxListHeightDp = 400;

    readonly Action<string> _onOpenMod;
    readonly Action<long> _onDismissCrash;

    public LogDiagnosisDialog(
        Activity activity,
        ProcessCrashSummary crash,
        IReadOnlyList<LogDiagnosis> diagnoses,
        Action<string> onOpenMod = null,
        Action<long> onDismissCrash = null) : base(activity)
    {
        _onOpenMod = onOpenMod;
        _onDismissCrash = onDismissCrash;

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

        var title = new TextView(activity) { Text = LauncherLanguage.T("Crash & Error Diagnosis", "วิเคราะห์สาเหตุแครชและ Error") };
        title.SetTextSize(ComplexUnitType.Sp, 18);
        title.SetTextColor(LauncherTheme.Parse(LauncherTheme.TextPrimaryHex));
        title.SetTypeface(LauncherTheme.TitleTypeface, TypefaceStyle.Normal);
        card.AddView(title);

        var subtitle = new TextView(activity)
        {
            Text = BuildSubtitle(crash, diagnoses)
        };
        subtitle.SetTextSize(ComplexUnitType.Sp, 12);
        subtitle.SetTextColor(LauncherTheme.Parse(LauncherTheme.StatusErrorTextHex));
        subtitle.SetPadding(0, UI.Dp(activity, 4), 0, 0);
        card.AddView(subtitle);

        var list = CreateList(activity, crash, diagnoses);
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

    LinearLayout CreateList(
        Activity activity,
        ProcessCrashSummary crash,
        IReadOnlyList<LogDiagnosis> diagnoses)
    {
        var list = new LinearLayout(activity) { Orientation = Orientation.Vertical };
        bool hasAny = false;

        if (crash is not null)
        {
            list.AddView(CreateCrashCard(activity, crash));
            hasAny = true;
        }

        if (diagnoses is not null)
        {
            for (int i = 0; i < diagnoses.Count; i++)
            {
                var item = CreateDiagnosisCard(activity, diagnoses[i]);
                var lp = new LinearLayout.LayoutParams(
                    ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
                if (hasAny)
                    lp.TopMargin = UI.Dp(activity, 10);
                list.AddView(item, lp);
                hasAny = true;
            }
        }

        return list;
    }

    LinearLayout CreateCrashCard(Activity activity, ProcessCrashSummary crash)
    {
        var (crashTitle, crashExplanation, crashAction) = LauncherLanguage.FormatCrash(crash);

        var box = new LinearLayout(activity) { Orientation = Orientation.Vertical };
        box.SetPadding(UI.Dp(activity, 12), UI.Dp(activity, 10),
                       UI.Dp(activity, 12), UI.Dp(activity, 10));
        box.Background = LauncherTheme.CreateSurfaceDrawable(
            activity, LauncherTheme.StatusErrorBackgroundHex,
            LauncherTheme.ChipRadiusDp, LauncherTheme.StatusErrorTextHex);

        var title = new TextView(activity) { Text = crashTitle };
        title.SetTextSize(ComplexUnitType.Sp, 14);
        title.SetTypeface(LauncherTheme.TitleTypeface, TypefaceStyle.Normal);
        title.SetTextColor(LauncherTheme.Parse(LauncherTheme.StatusErrorTextHex));
        box.AddView(title);

        var body = new TextView(activity) { Text = crashExplanation };
        body.SetTextSize(ComplexUnitType.Sp, 12);
        body.SetTextColor(LauncherTheme.Parse(LauncherTheme.TextPrimaryHex));
        body.SetLineSpacing(0, 1.15f);
        body.SetPadding(0, UI.Dp(activity, 6), 0, 0);
        box.AddView(body);

        var fix = new TextView(activity) { Text = LauncherLanguage.T("Fix: ", "วิธีแก้: ") + crashAction };
        fix.SetTextSize(ComplexUnitType.Sp, 12);
        fix.SetTextColor(LauncherTheme.Parse(LauncherTheme.AccentHex));
        fix.SetLineSpacing(0, 1.15f);
        fix.SetPadding(0, UI.Dp(activity, 6), 0, 0);
        box.AddView(fix);

        if (_onDismissCrash is not null)
        {
            var dismiss = new TextView(activity)
            {
                Text = LauncherLanguage.T("Dismiss crash alert", "ปิดการแจ้งเตือนแครชนี้"),
                Gravity = GravityFlags.Center,
                Clickable = true,
                Focusable = true
            };
            dismiss.SetTextSize(ComplexUnitType.Sp, 12);
            dismiss.SetTypeface(LauncherTheme.TitleTypeface, TypefaceStyle.Normal);
            dismiss.SetTextColor(LauncherTheme.Parse(LauncherTheme.TextPrimaryHex));
            dismiss.SetMinHeight(UI.Dp(activity, 48));
            dismiss.SetPadding(UI.Dp(activity, 12), UI.Dp(activity, 8),
                               UI.Dp(activity, 12), UI.Dp(activity, 8));
            dismiss.Background = UI.CreateRippleDrawable(
                activity, LauncherTheme.SurfaceVariantHex, LauncherTheme.ChipRadiusDp);
            dismiss.Click += (s, e) =>
            {
                Dismiss();
                _onDismissCrash(crash.TimestampUtcMs);
            };
            box.AddView(dismiss, new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
            { TopMargin = UI.Dp(activity, 8) });
        }

        return box;
    }

    LinearLayout CreateDiagnosisCard(Activity activity, LogDiagnosis diag)
    {
        var (diagTitle, diagSummary, diagAction) = LauncherLanguage.FormatDiagnosis(diag);

        var box = new LinearLayout(activity) { Orientation = Orientation.Vertical };
        box.SetPadding(UI.Dp(activity, 12), UI.Dp(activity, 10),
                       UI.Dp(activity, 12), UI.Dp(activity, 10));
        box.Background = LauncherTheme.CreateSurfaceDrawable(
            activity, LauncherTheme.SurfaceVariantHex,
            LauncherTheme.ChipRadiusDp, LauncherTheme.DividerHex);

        var header = new LinearLayout(activity) { Orientation = Orientation.Horizontal };
        header.SetGravity(GravityFlags.CenterVertical);

        var titleText = diag.Occurrences > 1
            ? $"{diagTitle} (x{diag.Occurrences})"
            : diagTitle;
        var title = new TextView(activity) { Text = titleText };
        title.SetTextSize(ComplexUnitType.Sp, 14);
        title.SetTypeface(LauncherTheme.TitleTypeface, TypefaceStyle.Normal);
        title.SetTextColor(LauncherTheme.Parse(LauncherTheme.StatusErrorTextHex));
        header.AddView(title, new LinearLayout.LayoutParams(
            0, ViewGroup.LayoutParams.WrapContent, 1f));
        box.AddView(header);

        if (!string.IsNullOrEmpty(diag.CulpritMod))
        {
            var culprit = new TextView(activity) { Text = LauncherLanguage.T("Mod: ", "ม็อด: ") + diag.CulpritMod };
            culprit.SetTextSize(ComplexUnitType.Sp, 12);
            culprit.SetTypeface(LauncherTheme.TitleTypeface, TypefaceStyle.Normal);
            culprit.SetTextColor(LauncherTheme.Parse(LauncherTheme.TextPrimaryHex));
            culprit.SetPadding(0, UI.Dp(activity, 4), 0, 0);
            box.AddView(culprit);
        }

        var summary = new TextView(activity) { Text = diagSummary };
        summary.SetTextSize(ComplexUnitType.Sp, 12);
        summary.SetTextColor(LauncherTheme.Parse(LauncherTheme.TextSecondaryHex));
        summary.SetLineSpacing(0, 1.15f);
        summary.SetPadding(0, UI.Dp(activity, 4), 0, 0);
        box.AddView(summary);

        var action = new TextView(activity) { Text = LauncherLanguage.T("Fix: ", "วิธีแก้: ") + diagAction };
        action.SetTextSize(ComplexUnitType.Sp, 12);
        action.SetTextColor(LauncherTheme.Parse(LauncherTheme.AccentHex));
        action.SetLineSpacing(0, 1.15f);
        action.SetPadding(0, UI.Dp(activity, 4), 0, 0);
        box.AddView(action);

        var sample = new TextView(activity) { Text = diag.SampleLine };
        sample.SetTextSize(ComplexUnitType.Sp, 10);
        sample.SetTypeface(Typeface.Monospace, TypefaceStyle.Normal);
        sample.SetTextColor(LauncherTheme.Parse(LauncherTheme.TextSecondaryHex));
        sample.SetMaxLines(2);
        sample.Ellipsize = TextUtils.TruncateAt.End;
        sample.SetPadding(0, UI.Dp(activity, 6), 0, 0);
        box.AddView(sample);

        if (!string.IsNullOrEmpty(diag.CulpritMod) && _onOpenMod is not null)
        {
            var openBtn = new TextView(activity)
            {
                Text = LauncherLanguage.T("Open Mod: ", "ไปที่ม็อด: ") + diag.CulpritMod,
                Gravity = GravityFlags.Center,
                Clickable = true,
                Focusable = true
            };
            openBtn.SetTextSize(ComplexUnitType.Sp, 12);
            openBtn.SetTypeface(LauncherTheme.TitleTypeface, TypefaceStyle.Normal);
            openBtn.SetTextColor(LauncherTheme.Parse(LauncherTheme.StatusOkTextHex));
            openBtn.SetSingleLine(true);
            openBtn.Ellipsize = TextUtils.TruncateAt.End;
            openBtn.SetMinHeight(UI.Dp(activity, 48));
            openBtn.SetPadding(UI.Dp(activity, 12), UI.Dp(activity, 8),
                               UI.Dp(activity, 12), UI.Dp(activity, 8));
            openBtn.Background = UI.CreateRippleDrawable(
                activity, LauncherTheme.StatusOkBackgroundHex,
                LauncherTheme.ChipRadiusDp, LauncherTheme.StatusOkTextHex);
            openBtn.Click += (s, e) =>
            {
                Dismiss();
                _onOpenMod(diag.CulpritMod);
            };
            box.AddView(openBtn, new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
            { TopMargin = UI.Dp(activity, 8) });
        }

        return box;
    }

    static string BuildSubtitle(ProcessCrashSummary crash, IReadOnlyList<LogDiagnosis> diagnoses)
    {
        int count = diagnoses?.Count ?? 0;
        if (LauncherLanguage.IsThai)
        {
            if (crash is not null && count > 0)
                return $"พบแครชระบบ 1 รายการ · แปล Error ได้ {count} รายการ";
            if (crash is not null)
                return "รอบล่าสุดถูก Android สั่งปิดเงียบ";
            return $"แปล Error ได้ {count} รายการ";
        }

        if (crash is not null && count > 0)
            return $"1 system crash · {Count(count, "explained error")}";
        if (crash is not null)
            return "Last session closed silently by Android";
        return Count(count, "explained error");
    }

    static string Count(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";

    public override void Show()
    {
        base.Show();
        Window?.SetLayout(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
        Window?.SetDimAmount(0.6f);
    }
}
