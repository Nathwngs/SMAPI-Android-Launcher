using Android.Content;
using Android.Content.Res;
using Android.Graphics;
using Android.Text;
using Android.Util;
using Android.Views;
using Android.Widget;
using AndroidX.AppCompat.Widget;
using AndroidX.CardView.Widget;
using AndroidX.RecyclerView.Widget;
using System;
using Orientation = Android.Widget.Orientation;

namespace Launcher.UI;

internal class ModViewHolder : RecyclerView.ViewHolder
{
    const float DisabledAlpha = 0.45f;

    private readonly View _content;
    private readonly TextView _name;
    private readonly TextView _detail;
    private readonly LinearLayout _badgeRow;
    private readonly TextView _issueBadge;
    private readonly TextView _updateBadge;
    private readonly SwitchCompat _toggle;
    private readonly Action<ModInfo, View> _onClicked;
    private readonly Action<ModInfo> _onToggled;
    private ModInfo? _mod;

    private ModViewHolder(View root, View content, TextView name, TextView detail,
                          LinearLayout badgeRow, TextView issueBadge, TextView updateBadge,
                          SwitchCompat toggle,
                          Action<ModInfo, View> onClicked,
                          Action<ModInfo> onToggled) : base(root)
    {
        _content = content;
        _name = name;
        _detail = detail;
        _badgeRow = badgeRow;
        _issueBadge = issueBadge;
        _updateBadge = updateBadge;
        _toggle = toggle;
        _onClicked = onClicked;
        _onToggled = onToggled;

        root.Click += (s, e) =>
        {
            if (_mod != null) _onClicked(_mod, root);
        };

        // Bind ตั้ง Checked ให้ตรงกับ state จริงอยู่แล้ว ค่าที่ต่างจึงเป็นการกดของผู้ใช้เท่านั้น
        toggle.CheckedChange += (s, e) =>
        {
            if (_mod != null && e.IsChecked != _mod.Enabled)
                _onToggled(_mod);
        };
    }

    public static ModViewHolder Create(Context context, Action<ModInfo, View> onClicked,
                                       Action<ModInfo> onToggled)
    {
        var card = new CardView(context)
        {
            Radius = UI.Dp(context, 14),
            CardElevation = 0,
            UseCompatPadding = true
        };
        card.SetCardBackgroundColor(LauncherTheme.Parse(LauncherTheme.CardBackgroundHex));
        int sideMargin = UI.Dp(context, 8);
        card.LayoutParameters = new RecyclerView.LayoutParams(
            ViewGroup.LayoutParams.MatchParent,
            ViewGroup.LayoutParams.WrapContent)
        {
            LeftMargin = sideMargin,
            RightMargin = sideMargin
        };

        // สองบรรทัดต่อการ์ด (ชื่อ / version · size · date) + switch เปิด/ปิด mod ที่ขวาสุด
        var row = new LinearLayout(context) { Orientation = Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);
        row.SetPadding(UI.Dp(context, 16), UI.Dp(context, 6),
                       UI.Dp(context, 12), UI.Dp(context, 6));
        card.AddView(row);

        var column = new LinearLayout(context) { Orientation = Orientation.Vertical };
        row.AddView(column, new LinearLayout.LayoutParams(
            0, ViewGroup.LayoutParams.WrapContent, 1f));

        var name = new TextView(context);
        name.SetTextSize(ComplexUnitType.Sp, 15);
        name.SetTextColor(LauncherTheme.Parse(LauncherTheme.TextPrimaryHex));
        name.SetTypeface(LauncherTheme.TitleTypeface, TypefaceStyle.Normal);
        name.SetSingleLine(true);
        name.Ellipsize = TextUtils.TruncateAt.End;

        var detail = new TextView(context);
        detail.SetTextSize(ComplexUnitType.Sp, 12);
        detail.SetTextColor(LauncherTheme.Parse(LauncherTheme.TextSecondaryHex));
        detail.SetSingleLine(true);
        detail.Ellipsize = TextUtils.TruncateAt.End;
        detail.LayoutParameters = new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent,
            ViewGroup.LayoutParams.WrapContent)
        { TopMargin = UI.Dp(context, 3) };

        var badgeRow = new LinearLayout(context) { Orientation = Orientation.Horizontal };
        badgeRow.Visibility = ViewStates.Gone;
        badgeRow.LayoutParameters = new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent,
            ViewGroup.LayoutParams.WrapContent)
        { TopMargin = UI.Dp(context, 4) };

        var issueBadge = new TextView(context);
        issueBadge.SetTextSize(ComplexUnitType.Sp, 11);
        issueBadge.SetTypeface(LauncherTheme.TitleTypeface, TypefaceStyle.Normal);
        issueBadge.SetSingleLine(true);
        issueBadge.SetPadding(UI.Dp(context, 8), UI.Dp(context, 2),
                              UI.Dp(context, 8), UI.Dp(context, 2));
        issueBadge.Visibility = ViewStates.Gone;
        issueBadge.LayoutParameters = new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.WrapContent,
            ViewGroup.LayoutParams.WrapContent)
        { RightMargin = UI.Dp(context, 6) };
        badgeRow.AddView(issueBadge);

        var updateBadge = new TextView(context);
        updateBadge.SetTextSize(ComplexUnitType.Sp, 11);
        updateBadge.SetTypeface(LauncherTheme.TitleTypeface, TypefaceStyle.Normal);
        updateBadge.SetSingleLine(true);
        updateBadge.SetPadding(UI.Dp(context, 8), UI.Dp(context, 2),
                               UI.Dp(context, 8), UI.Dp(context, 2));
        updateBadge.Visibility = ViewStates.Gone;
        badgeRow.AddView(updateBadge);

        column.AddView(name);
        column.AddView(detail);
        column.AddView(badgeRow);

        var toggle = new SwitchCompat(context);
        toggle.ThumbTintList = TintStates(LauncherTheme.AccentHex, LauncherTheme.TextSecondaryHex);
        toggle.TrackTintList = TintStates(LauncherTheme.StatusOkBackgroundHex,
                                          LauncherTheme.SurfaceVariantHex);
        toggle.LayoutParameters = new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.WrapContent,
            ViewGroup.LayoutParams.WrapContent)
        { LeftMargin = UI.Dp(context, 8) };
        row.AddView(toggle);

        return new ModViewHolder(card, column, name, detail, badgeRow, issueBadge, updateBadge, toggle, onClicked, onToggled);
    }

    static ColorStateList TintStates(string checkedHex, string normalHex) =>
        new(
            new[] { new[] { Android.Resource.Attribute.StateChecked }, new int[0] },
            new[]
            {
                LauncherTheme.Parse(checkedHex).ToArgb(),
                LauncherTheme.Parse(normalHex).ToArgb(),
            });

    public void Bind(ModInfo mod, bool togglesEnabled = true)
    {
        _mod = mod;
        // รีเซ็ตสีการ์ดทุกครั้งที่ bind กันสี highlight ค้างจาก view ที่ถูก recycle
        ((CardView)ItemView).SetCardBackgroundColor(
            LauncherTheme.Parse(LauncherTheme.CardBackgroundHex));
        _name.Text = mod.NameUIText;
        _detail.Text = $"{mod.VersionUIText} · {mod.SizeUIText} · {mod.DateUIText}";
        _toggle.ContentDescription = $"Toggle {mod.NameUIText}";

        bool showIssue = mod.TotalIssueCount > 0;
        if (showIssue)
        {
            bool hasErrors = mod.ErrorCount > 0;
            _issueBadge.Text = ModHealthDialog.FormatCounts(mod.ErrorCount, mod.WarningCount);
            _issueBadge.SetTextColor(LauncherTheme.Parse(
                hasErrors ? LauncherTheme.StatusErrorTextHex : LauncherTheme.WarningTextHex));
            _issueBadge.Background = LauncherTheme.CreateSurfaceDrawable(
                ItemView.Context,
                hasErrors ? LauncherTheme.StatusErrorBackgroundHex : LauncherTheme.SurfaceVariantHex,
                8);
            _issueBadge.Visibility = ViewStates.Visible;
        }
        else
        {
            _issueBadge.Visibility = ViewStates.Gone;
        }

        var upd = mod.UpdateInfo;
        bool showUpdate = upd is not null && upd.IsActionable;
        if (showUpdate)
        {
            bool isBroken = upd.CompatibilityLevel == ModAnalyzer.ModCompatibilityLevel.Incompatible;
            bool isAttention = upd.CompatibilityLevel == ModAnalyzer.ModCompatibilityLevel.NeedsAttention;
            if (isBroken)
            {
                _updateBadge.Text = upd.CompatibilityStatus;
                _updateBadge.SetTextColor(LauncherTheme.Parse(LauncherTheme.StatusErrorTextHex));
                _updateBadge.Background = LauncherTheme.CreateSurfaceDrawable(
                    ItemView.Context, LauncherTheme.StatusErrorBackgroundHex, 8);
            }
            else if (upd.HasUpdate)
            {
                _updateBadge.Text = $"Update v{upd.LatestVersion}";
                _updateBadge.SetTextColor(LauncherTheme.Parse(LauncherTheme.TextOnPrimaryHex));
                _updateBadge.Background = LauncherTheme.CreateSurfaceDrawable(
                    ItemView.Context, LauncherTheme.UpdateButtonHex, 8);
            }
            else if (isAttention)
            {
                _updateBadge.Text = upd.CompatibilityStatus;
                _updateBadge.SetTextColor(LauncherTheme.Parse(LauncherTheme.WarningTextHex));
                _updateBadge.Background = LauncherTheme.CreateSurfaceDrawable(
                    ItemView.Context, LauncherTheme.SurfaceVariantHex, 8);
            }
            _updateBadge.Visibility = ViewStates.Visible;
        }
        else
        {
            _updateBadge.Visibility = ViewStates.Gone;
        }

        _badgeRow.Visibility = (showIssue || showUpdate) ? ViewStates.Visible : ViewStates.Gone;

        // ต้อง dim ที่ content ข้างใน ไม่ใช่ ItemView เพราะ DefaultItemAnimator
        // จะ cross-fade แล้วเซ็ต itemView.Alpha กลับเป็น 1 ตอน NotifyItemChanged
        _content.Alpha = mod.Enabled ? 1f : DisabledAlpha;
        _toggle.Checked = mod.Enabled;
        _toggle.Enabled = togglesEnabled;
        _toggle.Alpha = togglesEnabled ? 1f : DisabledAlpha;
    }
}
