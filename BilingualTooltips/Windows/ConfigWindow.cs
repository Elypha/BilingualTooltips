using BilingualTooltips.Configuration;
using BilingualTooltips.Modules.Fonts;
using Miosuke.Configuration;
using Miosuke.UiHelper;

namespace BilingualTooltips.Windows;

public partial class ConfigWindow : Window, IDisposable
{
    private const string GeneralTabName = "General";
    private const string HistoryTabName = "History";
    private const string SearchTabName = "Search";
    private const string TooltipsTabName = "Tooltips";
    private const string GameUiTabName = "Game UI";
    private const string DialogueTabName = "NPC dialogue";
    private const string ResourcesTabName = "Resources";
    private static readonly Vector4 HistoryTabColour = Ui.HslaToDecimal(225, 1.00, 0.90);
    private static readonly Vector4 SearchTabColour = Ui.HslaToDecimal(320, 0.70, 0.86);
    private static readonly Vector4 TooltipsTabColour = Ui.HslaToDecimal(85, 0.58, 0.76);
    private static readonly Vector4 GameUiTabColour = Ui.HslaToDecimal(135, 0.71, 0.80);
    private static readonly Vector4 DialogueTabColour = Ui.HslaToDecimal(200, 1.00, 0.84);
    private static readonly Vector4 ResourcesTabColour = Ui.HslaToDecimal(270, 0.80, 0.86);
    private static readonly Vector4 HelpColour = Ui.HslaToDecimal(39, 1.00, 0.82);
    private static readonly string HelpLabel = $"Help {TranslationFonts.HelpIcon}###Help";
    private static readonly string HelpLabelUnread = $"Help {TranslationFonts.HelpIcon} •###Help";
    private static readonly BilingualTooltipsConfig DefaultConfig = new();
    private static readonly BttLanguage[] GameTextLanguages = [BttLanguage.Off, .. BttLanguageExtensions.AllLanguages];

    private readonly AlignedSettingsLayout _settingsLayout = new();
    private readonly BilingualTooltipsPlugin _plugin;
    private readonly ConfigTab[] _tabs;
    private string? _activeConfigTabName;
    private string? _requestedTabName;
    private IDisposable? _theme;

    public ConfigWindow(BilingualTooltipsPlugin plugin) : base("BilingualTooltips Configuration")
    {
        Size = new Vector2(550, 700);
        SizeCondition = ImGuiCond.FirstUseEver;

        _plugin = plugin;
        _tabs =
        [
            new ConfigTab(GeneralTabName, DrawGeneralTab, null),
            new ConfigTab(HistoryTabName, DrawHistoryTab, HistoryTabColour),
            new ConfigTab(SearchTabName, DrawSearchTab, SearchTabColour),
            new ConfigTab(TooltipsTabName, DrawTooltipsTab, TooltipsTabColour),
            new ConfigTab(GameUiTabName, DrawGameUiTab, GameUiTabColour),
            new ConfigTab(DialogueTabName, DrawDialogueTab, DialogueTabColour),
            new ConfigTab(ResourcesTabName, DrawResourcesTab, ResourcesTabColour),
        ];
    }

    public void Dispose()
    {
        ResetHistoryShowcase();
    }

    public void OpenResources()
    {
        _requestedTabName = ResourcesTabName;
        IsOpen = true;
    }

    public override void OnOpen()
    {
        _activeConfigTabName = null;
    }

    public override void OnClose()
    {
        ResetHistoryShowcase();
        MioConfig.Save();
    }

    public override void PreDraw() => _theme = _plugin.PushTheme();

    public override void PostDraw()
    {
        _theme?.Dispose();
        _theme = null;
    }

    public override void Draw()
    {
        if (!HistoryShowcaseActive) ResetHistoryShowcase();

        // take the request first, one made while drawing the tabs applies on the next frame
        var requestedTabName = _requestedTabName;
        _requestedTabName = null;

        using var tabBar = ImRaii.TabBar($"###{Name}[ConfigTabs]");
        if (!tabBar) return;

        foreach (var tab in _tabs)
        {
            var tabFlags = requestedTabName == tab.Name ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
            using var tabItem = BeginConfigTabItem(tab, tabFlags);
            if (!tabItem) continue;

            using var child = ImRaii.Child($"{tab.Name}Child");
            if (!child) continue;

            _activeConfigTabName = tab.Name;
            Gap(0.32f);
            tab.Draw();
        }

        DrawHelpButton();
    }

    private void DrawHelpButton()
    {
        var unread = _plugin.Changelog.HasUnread;
        var label = unread ? HelpLabelUnread : HelpLabel;
        using (_plugin.TranslationFonts.Ui.Push())
        using (ImRaii.PushColor(ImGuiCol.Text, HelpColour))
        {
            if (ImGui.TabItemButton(label, ImGuiTabItemFlags.Trailing | ImGuiTabItemFlags.NoTooltip))
                _plugin.HelpWindow.OpenGuide();
        }

        if (!ImGui.IsItemHovered()) return;
        ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        const string hint = "Open the guide, changelog and support links.";
        ImGui.SetTooltip(unread ? hint + "\nNew changelog available." : hint);
    }

    private void UpdateGameTextLanguages()
    {
        _plugin.GameTextStoreProvider.UpdateLanguages();
        _plugin.PackageHandler.OnUsageChanged();
    }

    private static readonly Vector2 PanelPadding = new(10f, 8f);

    // sized from what MeasurePanelHeight got last frame
    private static ImRaii.ChildDisposable BeginBorderedPanel(string id, float height)
    {
        using var styles = ImRaii.PushStyle(ImGuiStyleVar.ChildRounding, 6f).Push(ImGuiStyleVar.WindowPadding, PanelPadding);
        using var colours = ImRaii.PushColor(ImGuiCol.ChildBg, Vector4.Zero).Push(ImGuiCol.Border, new Vector4(1f, 1f, 1f, 0.18f));
        return ImRaii.Child(id, new Vector2(-1, height), true, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
    }

    private static float MeasurePanelHeight(float contentStartY) =>
        MathF.Ceiling(ImGui.GetCursorPosY() - contentStartY - ImGui.GetStyle().ItemSpacing.Y + (PanelPadding.Y * 2));

    private static void Gap(float lines) => ImGui.SetCursorPosY(ImGui.GetCursorPosY() + (lines * ImGui.GetTextLineHeight()));

    private static void SectionGap() => Gap(0.8f);

    private static void SubsectionGap() => Gap(0.6f);

    private static void DrawGameTextLanguageRow(
        AlignedSettingsLayout.Scope layout,
        string label,
        string id,
        BttLanguage current,
        Action<BttLanguage> onChanged)
    {
        layout.BeginRow(label, Ui.ColourWhiteDim);
        ImGui.SetNextItemWidth(160);
        using var background = SettingsControls.PushManagedControlBackground(true);
        using var combo = ImRaii.Combo(id, current.DisplayName());
        if (!combo) return;

        foreach (var language in GameTextLanguages)
        {
            if (ImGui.Selectable(language.DisplayName(), language == current) && language != current)
            {
                onChanged(language);
            }
        }
    }

    private static ImRaii.TabItemDisposable BeginConfigTabItem(ConfigTab tab, ImGuiTabItemFlags flags)
    {
        using var textColour = ImRaii.PushColor(ImGuiCol.Text, tab.Colour.GetValueOrDefault(), tab.Colour.HasValue);
        return ImRaii.TabItem(tab.Name, flags);
    }

    private readonly record struct ConfigTab(string Name, Action Draw, Vector4? Colour);
}
