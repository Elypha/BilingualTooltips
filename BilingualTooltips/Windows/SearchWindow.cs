using BilingualTooltips.Modules.Package;
using BilingualTooltips.Modules.Search;
using Dalamud.Interface.Components;
using Miosuke.Configuration;
using Miosuke.UiHelper;

namespace BilingualTooltips.Windows;

public sealed class SearchWindow : Window, IDisposable
{
    private const string HelpText =
        "Type part of a name in the left language, the results show it in the right language. " +
        "The arrows button swaps the two languages, and the line between them can be dragged.\n\n" +
        "Copy icon: left-click copies the left name, right-click the right one.\n\n" +
        "Searches the names of items, actions, traits, mounts, minions, duties, cosmic missions and dyes. " +
        "Case, accents and kana type don't matter.\n\n" +
        "Languages your client doesn't have need the resource package.";

    private readonly BilingualTooltipsPlugin _plugin;
    private readonly GameTextSearch _search;
    private IDisposable? _theme;
    private string _query = "";
    private bool _focusQuery;

    public SearchWindow(BilingualTooltipsPlugin plugin) : base("Search###BTT Search")
    {
        _plugin = plugin;
        _search = new GameTextSearch(plugin.GameTextStoreProvider);
        Size = new Vector2(560, 420);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public void Dispose()
    {
        _search.Clear();
    }

    public override void OnOpen()
    {
        _focusQuery = true;
    }

    public override void OnClose()
    {
        _search.Clear();
    }

    public override void PreDraw() => _theme = _plugin.PushTheme();

    public override void PostDraw()
    {
        _theme?.Dispose();
        _theme = null;
    }

    public override void Draw()
    {
        using var font = _plugin.TranslationFonts.Ui.Push();
        var source = _plugin.Config.SearchSourceLanguage;
        var target = _plugin.Config.SearchTargetLanguage;
        _search.Use(source, target);
        var sourceState = _search.Prepare(source);
        var targetState = _search.Prepare(target);

        GameTextSearchResult? result = null;
        if (sourceState == PackageDataState.Ready && targetState == PackageDataState.Ready && _query.Length > 0)
        {
            _search.Search(_query, source, target);
            if (_search.Result is { } current && current.Source == source && current.Target == target) result = current;
        }

        DrawQuery(result);
        if (sourceState != PackageDataState.Ready) DrawState(source, sourceState);
        else if (targetState != PackageDataState.Ready) DrawState(target, targetState);
        DrawTable(result);
    }

    private void DrawQuery(GameTextSearchResult? result)
    {
        var style = ImGui.GetStyle();
        var countWidth = ImGui.CalcTextSize("0000").X;
        var clearWidth = ImGui.CalcTextSize("Clear").X + (style.FramePadding.X * 2f);
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - countWidth - clearWidth - IconWidth(FontAwesomeIcon.InfoCircle) - (style.ItemSpacing.X * 3f));
        if (_focusQuery)
        {
            ImGui.SetKeyboardFocusHere();
            _focusQuery = false;
        }

        ImGui.InputTextWithHint("##BTTSearchQuery", "Search names", ref _query, 256);

        ImGui.SameLine();
        var count = result is { Truncated: true } ? $"{result.Rows.Length}+" : $"{result?.Rows.Length ?? 0}";
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + countWidth - ImGui.CalcTextSize(count).X);
        ImGui.TextDisabled(count);

        ImGui.SameLine();
        if (ImGui.Button("Clear"))
        {
            _query = "";
            _focusQuery = true;
        }

        ImGui.SameLine();
        DrawHelp();
    }

    private static void DrawHelp()
    {
        ImGui.AlignTextToFramePadding();
        using (ImRaii.PushFont(UiBuilder.IconFont))
        {
            ImGui.TextDisabled(FontAwesomeIcon.InfoCircle.ToIconString());
        }

        if (!ImGui.IsItemHovered()) return;

        using var tooltip = ImRaii.Tooltip();
        using var wrap = ImRaii.TextWrapPos(ImGui.GetFontSize() * 30f);
        ImGui.TextUnformatted(HelpText);
    }

    private void DrawState(BttLanguage language, PackageDataState state)
    {
        if (state is PackageDataState.NotLoaded or PackageDataState.Loading)
        {
            ImGui.TextDisabled($"Loading {language.DisplayName()}...");
            return;
        }

        ImGui.TextColored(Ui.ColourYellow, state == PackageDataState.PackageMissing
            ? $"{language.DisplayName()} needs the resource package."
            : $"{language.DisplayName()} failed to load.");
        ImGui.SameLine();
        if (ImGui.SmallButton("Open Resources"))
        {
            _plugin.ConfigWindow.OpenResources();
        }
    }

    private void DrawTable(GameTextSearchResult? result)
    {
        using var table = ImRaii.Table(
            "##BTTSearch",
            3,
            ImGuiTableFlags.ScrollY | ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.Resizable | ImGuiTableFlags.NoPadOuterX);
        if (!table) return;

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("Source", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("Target", ImGuiTableColumnFlags.WidthStretch | ImGuiTableColumnFlags.NoResize);
        ImGui.TableSetupColumn("Icon", ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.NoResize, IconButtonWidth(FontAwesomeIcon.ExchangeAlt));
        DrawLanguageRow();
        if (result == null) return;

        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(result.Rows.Length);
        while (clipper.Step())
        {
            for (var i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
            {
                DrawRow(result.Rows[i], i);
            }
        }

        clipper.Destroy();
    }

    private void DrawLanguageRow()
    {
        var config = _plugin.Config;
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        DrawLanguageCombo("##BTTSearchSource", ref config.SearchSourceLanguage);

        ImGui.TableNextColumn();
        DrawLanguageCombo("##BTTSearchTarget", ref config.SearchTargetLanguage);

        ImGui.TableNextColumn();
        if (ImGuiComponents.IconButton("BTTSearchSwap", FontAwesomeIcon.ExchangeAlt))
        {
            (config.SearchSourceLanguage, config.SearchTargetLanguage) = (config.SearchTargetLanguage, config.SearchSourceLanguage);
            MioConfig.Save();
        }
    }

    private static void DrawLanguageCombo(string id, ref BttLanguage current)
    {
        ImGui.SetNextItemWidth(-1);
        using var combo = ImRaii.Combo(id, current.DisplayName());
        if (!combo) return;

        foreach (var language in BttLanguageExtensions.AllLanguages)
        {
            if (!ImGui.Selectable(language.DisplayName(), language == current) || language == current) continue;

            current = language;
            MioConfig.Save();
        }
    }

    private static void DrawRow(GameTextSearchRow row, int index)
    {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(row.Source);

        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        if (row.Target.Length > 0) ImGui.TextUnformatted(row.Target);
        else ImGui.TextDisabled("-");

        ImGui.TableNextColumn();
        if (ImGuiComponents.IconButton(index, FontAwesomeIcon.Copy))
        {
            ImGui.SetClipboardText(row.Source);
        }

        if (row.Target.Length > 0 && ImGui.IsItemClicked(ImGuiMouseButton.Right))
        {
            ImGui.SetClipboardText(row.Target);
        }
    }

    private static float IconButtonWidth(FontAwesomeIcon icon) => IconWidth(icon) + (ImGui.GetStyle().FramePadding.X * 2f);

    private static float IconWidth(FontAwesomeIcon icon)
    {
        using var font = ImRaii.PushFont(UiBuilder.IconFont);
        return ImGui.CalcTextSize(icon.ToIconString()).X;
    }
}
