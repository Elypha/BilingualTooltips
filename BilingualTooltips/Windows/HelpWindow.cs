using Dalamud;
using Dalamud.Interface.ManagedFontAtlas;

namespace BilingualTooltips.Windows;

public sealed partial class HelpWindow : Window, IDisposable
{
    private enum Page { Guide, Changelog, Support }

    private readonly BilingualTooltipsPlugin _plugin;
    private readonly IFontHandle _headingFont;
    private Page? _requestedPage;
    private bool _visitedChangelog;
    private IDisposable? _theme;

    public HelpWindow(BilingualTooltipsPlugin plugin) : base("BilingualTooltips Help")
    {
        _plugin = plugin;
        Size = new Vector2(720, 760);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(280, 180) };

        TitleBarButtons.Add(new TitleBarButton
        {
            Icon = FontAwesomeIcon.Cog,
            IconOffset = new Vector2(1.5f, 1f),
            Click = _ =>
            {
                _plugin.ConfigWindow.IsOpen = true;
                _plugin.ConfigWindow.BringToFront();
            },
            ShowTooltip = () => ImGui.SetTooltip("Open settings"),
        });

        _guides =
        [
            LoadGuide("en", "English", "GUIDE.md"),
            LoadGuide("ja", "日本語", "GUIDE.ja.md"),
            LoadGuide("zh", "简体中文", "GUIDE.zh-Hans.md"),
        ];
        var language = plugin.Config.GuideLanguage ?? Service.PluginInterface.UiLanguage;
        _guide = _guides.FirstOrDefault(guide => guide.Code == language) ?? _guides[0];

        var glyphs = new FluentGlyphRangeBuilder().With(' ', '~');
        foreach (var title in plugin.Changelog.Headings.Concat(_guides.SelectMany(guide => guide.View.Headings)))
            glyphs.With(title);
        var ranges = glyphs.Build();
        _headingFont = Service.PluginInterface.UiBuilder.FontAtlas.NewDelegateFontHandle(toolkit => toolkit.OnPreBuild(preBuild =>
        {
            preBuild.Font = preBuild.AddDalamudAssetFont(DalamudAsset.NotoSansCjkRegular, new SafeFontConfig
            {
                SizePx = 22f,
                PixelSnapH = true,
                GlyphRanges = ranges,
            });
        }));
    }

    public void Dispose() => _headingFont.Dispose();

    public void OpenGuide() => OpenPage(Page.Guide);
    public void OpenChangelog() => OpenPage(Page.Changelog);

    private void OpenPage(Page page)
    {
        _requestedPage = page;
        IsOpen = true;
        BringToFront();
    }

    public override void OnOpen() => _visitedChangelog = false;

    public override void PreDraw() => _theme = _plugin.PushTheme();

    public override void PostDraw()
    {
        _theme?.Dispose();
        _theme = null;
    }

    public override void Draw()
    {
        using var font = _plugin.TranslationFonts.Ui.Push();
        using var tabs = ImRaii.TabBar("##HelpTabs");
        if (!tabs) return;

        DrawTab(Page.Guide, "Guide");
        DrawTab(Page.Changelog, _plugin.Changelog.HasUnread ? "Changelog  •###Changes" : "Changelog###Changes");
        DrawTab(Page.Support, "Support");
    }

    private void DrawTab(Page page, string label)
    {
        var flags = _requestedPage == page ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
        using var tab = ImRaii.TabItem(label, flags);
        // SetSelected can take a frame
        if (!tab || (_requestedPage.HasValue && _requestedPage != page)) return;
        _requestedPage = null;

        if (page == Page.Guide) DrawGuideLanguage();
        if (page == Page.Changelog && !_visitedChangelog) ImGuiP.SetNextWindowScroll(Vector2.Zero);
        using var child = BeginPage();
        if (!child) return;

        switch (page)
        {
            case Page.Guide:
                _guide.View.Draw(_headingFont);
                break;
            case Page.Changelog:
                if (!_visitedChangelog)
                {
                    _plugin.Changelog.BeginVisit();
                    _visitedChangelog = true;
                }
                _plugin.Changelog.Draw(_headingFont);
                break;
            case Page.Support:
                DrawSupport();
                break;
        }
    }

    private static ImRaii.ChildDisposable BeginPage()
    {
        var em = ImGui.GetFontSize();
        var width = ImGui.GetContentRegionAvail().X - ImGui.GetStyle().ScrollbarSize;
        var margin = MathF.Max(em, (width - 42 * em) / 2);
        using var padding = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(margin, em));
        return ImRaii.Child("##Page", Vector2.Zero, false, ImGuiWindowFlags.AlwaysUseWindowPadding | ImGuiWindowFlags.NoBackground);
    }
}
