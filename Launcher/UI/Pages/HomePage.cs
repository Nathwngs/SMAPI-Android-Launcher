using Android.App;
using Android.Content;
using Android.Graphics;
using Android.Util;
using Android.Views;
using Android.Widget;
using Launcher.Tool;
using ModAnalyzer;
using System;
using System.Threading.Tasks;
using Xamarin.Essentials;

namespace Launcher.UI.Pages;

public class HomePage : LinearLayout
{
    enum PlayGameState
    {
        GameNotInstalled,
        GameInstalled,
        GameInstalledButNotSupport,
    }

    readonly PrimaryActionButton _playGameButton;
    readonly LinearLayout _crashBanner;
    readonly TextView _crashTitle;
    ProcessCrashSummary _latestCrash;

    public HomePage(Context context) : base(context)
    {
        Orientation = Orientation.Vertical;
        SetBackgroundColor(LauncherTheme.Parse(LauncherTheme.BackgroundHex));
        LayoutParameters = new ViewGroup.LayoutParams(
            ViewGroup.LayoutParams.MatchParent,
            ViewGroup.LayoutParams.MatchParent);

        string headerTitle = "Home";
        if (ApkTool.IsDebugMode) headerTitle += " (Debug Mode)";
        AddView(new PageHeader(context, headerTitle), new LayoutParams(
            ViewGroup.LayoutParams.MatchParent,
            ViewGroup.LayoutParams.WrapContent));

        var body = CreateBody(context);
        var scroll = new ScrollView(context) { FillViewport = false };
        scroll.AddView(body, new ScrollView.LayoutParams(
            ViewGroup.LayoutParams.MatchParent,
            ViewGroup.LayoutParams.WrapContent));
        AddView(scroll, new LayoutParams(
            ViewGroup.LayoutParams.MatchParent, 0, 1f));

        var cardLayoutParams = new LayoutParams(
            ViewGroup.LayoutParams.MatchParent,
            ViewGroup.LayoutParams.WrapContent)
        {
            BottomMargin = UI.Dp(context, 12)
        };

        body.AddView(new GameInfoCard(context), cardLayoutParams);
        body.AddView(new SMAPIInfoCard(context), cardLayoutParams);

        (_crashBanner, _crashTitle) = CreateCrashBanner(context);
        _crashBanner.Visibility = ViewStates.Gone;
        _crashBanner.Click += (s, e) => ShowCrashDialog();
        body.AddView(_crashBanner, cardLayoutParams);

        _playGameButton = CreatePrimaryButton(context, GetPlayGameButtonText());
        _playGameButton.Click += OnPlayButtonClick;
        body.AddView(_playGameButton);

        CheckLastProcessCrash();
    }

    static (LinearLayout Banner, TextView Title) CreateCrashBanner(Context context)
    {
        var banner = new LinearLayout(context)
        {
            Orientation = Orientation.Vertical,
            Clickable = true,
            Focusable = true
        };
        banner.SetMinimumHeight(UI.Dp(context, 48));
        banner.SetPadding(UI.Dp(context, 14), UI.Dp(context, 12),
                          UI.Dp(context, 14), UI.Dp(context, 12));
        banner.Background = UI.CreateRippleDrawable(
            context, LauncherTheme.StatusErrorBackgroundHex,
            LauncherTheme.ChipRadiusDp, LauncherTheme.StatusErrorTextHex);

        var title = new TextView(context);
        title.SetTextSize(ComplexUnitType.Sp, 13);
        title.SetTextColor(LauncherTheme.Parse(LauncherTheme.StatusErrorTextHex));
        title.SetTypeface(LauncherTheme.TitleTypeface, TypefaceStyle.Normal);
        banner.AddView(title);

        var hint = new TextView(context)
        {
            Text = LauncherLanguage.T(
                "Last session closed unexpectedly. Tap to view cause and fixes.",
                "รอบล่าสุดเกมปิดตัวเองกะทันหัน แตะเพื่อดูสาเหตุและวิธีแก้")
        };
        hint.SetTextSize(ComplexUnitType.Sp, 12);
        hint.SetTextColor(LauncherTheme.Parse(LauncherTheme.TextSecondaryHex));
        hint.SetPadding(0, UI.Dp(context, 4), 0, 0);
        banner.AddView(hint);

        return (banner, title);
    }

    void CheckLastProcessCrash()
    {
        if (LauncherClassicMode.IsEnabled)
            return;

        Task.Run(() =>
        {
            var crash = ProcessExitTool.GetLatestCrash();
            if (crash is null)
                return;

            MainThread.BeginInvokeOnMainThread(() =>
            {
                _latestCrash = crash;
                var (crashTitle, _, _) = LauncherLanguage.FormatCrash(crash);
                _crashTitle.Text = crashTitle;
                _crashBanner.Visibility = ViewStates.Visible;
            });
        });
    }

    void ShowCrashDialog()
    {
        if (_latestCrash is null || Context is not Activity activity)
            return;

        new LogDiagnosisDialog(
            activity,
            _latestCrash,
            Array.Empty<LogDiagnosis>(),
            onDismissCrash: ts =>
            {
                ProcessExitTool.DismissCrash(ts);
                _latestCrash = null;
                _crashBanner.Visibility = ViewStates.Gone;
            }).Show();
    }

    PlayGameState GetPlayGameState()
    {
        if (GameApkTool.IsInstalled is false)
            return PlayGameState.GameNotInstalled;
        if (GameApkTool.IsGameVersionSupport is false)
            return PlayGameState.GameInstalledButNotSupport;
        return PlayGameState.GameInstalled;
    }

    string GetPlayGameButtonText()
    {
        switch (GetPlayGameState())
        {
            case PlayGameState.GameNotInstalled:
                return "Download Game From Store";
            case PlayGameState.GameInstalledButNotSupport:
                return "Please Update Game";
            case PlayGameState.GameInstalled:
                return "Play Game";
            default:
                throw new ArgumentOutOfRangeException();
        }
    }

    static LinearLayout CreateBody(Context context)
    {
        var body = new LinearLayout(context) { Orientation = Orientation.Vertical };
        body.SetPadding(
            UI.Dp(context, 16), UI.Dp(context, 16),
            UI.Dp(context, 16), UI.Dp(context, 20));
        return body;
    }

    static PrimaryActionButton CreatePrimaryButton(Context context, string text)
    {
        var button = new PrimaryActionButton(context, text, Resource.Drawable.ic_play);
        button.LayoutParameters = new LayoutParams(
            ViewGroup.LayoutParams.MatchParent,
            ViewGroup.LayoutParams.WrapContent)
        {
            TopMargin = UI.Dp(context, 8),
            BottomMargin = UI.Dp(context, 8)
        };
        return button;
    }

    void OnPlayButtonClick(object sender, EventArgs e)
    {
        switch (GetPlayGameState())
        {
            case PlayGameState.GameNotInstalled:
            case PlayGameState.GameInstalledButNotSupport:
                OpenPlayStore(Context, GameApkTool.GamePlayStorePackageName);
                return;
        }

        LauncherActivity.Instance.OnClickStartGame();
    }

    public static void OpenPlayStore(Context context, string packageName)
    {
        var uri = Android.Net.Uri.Parse($"https://play.google.com/store/apps/details?id={packageName}");
        var intent = new Intent(Intent.ActionView, uri);
        intent.AddFlags(ActivityFlags.NewTask);
        try
        {
            context.StartActivity(intent);
        }
        catch (ActivityNotFoundException e)
        {
            ErrorDialogTool.Show(e);
        }
    }
}
