using BilingualTooltips.Modules.GameText;
using BilingualTooltips.Modules.Lookup;
using Miosuke.UiHelper;

namespace BilingualTooltips.Windows;

public partial class ConfigWindow
{
    private string _historyShowcaseDisplayName = "";
    private BttLookupResolvedItem? _historyShowcaseItem;
    private BttLanguage? _historyShowcaseSecondaryLanguage;
    private float _historyShowcaseMeasuredHeight;
    private int _historyShowcaseGeneration = -1;

    private bool HistoryShowcaseActive =>
        IsOpen
        && _activeConfigTabName == GeneralTabName
        && _plugin.Config is { LookupHistoryEnabled: true, LookupHistoryShowcaseEnabled: true };

    private void PickHistoryShowcase()
    {
        var entries = _plugin.LookupHistory.Entries;
        if (entries.Count == 0)
        {
            ResetHistoryShowcase();
            return;
        }

        var entry = entries[Random.Shared.Next(entries.Count)];
        _historyShowcaseDisplayName = entry.DisplayName;
        _plugin.LookupResolver.SetRequirement(BttLookupResolver.ShowcaseConsumer, entry.Key.Kind);
        _historyShowcaseGeneration = _plugin.LookupResolver.Generation(entry.Key.Kind);
        _historyShowcaseItem = _plugin.LookupResolver.Resolve(entry.Key);
        _historyShowcaseSecondaryLanguage = SelectHistoryShowcaseSecondaryLanguage(_historyShowcaseItem, null);
        _historyShowcaseMeasuredHeight = 0;
    }

    private void DrawHistoryShowcase(string suffix)
    {
        if (!HistoryShowcaseActive) return;

        if (_historyShowcaseItem == null) PickHistoryShowcase();
        if (_historyShowcaseItem == null) return;

        RefreshHistoryShowcaseItemIfChanged();

        var panelHeight = _historyShowcaseMeasuredHeight > 0
            ? _historyShowcaseMeasuredHeight
            : ImGui.GetTextLineHeightWithSpacing() * 7f;

        using var panel = BeginBorderedPanel("##HistoryShowcasePanel", panelHeight);
        if (!panel) return;

        var contentStartY = ImGui.GetCursorPosY();
        DrawHistoryShowcaseHeader(suffix);

        foreach (var line in HistoryShowcaseLines(_historyShowcaseItem))
        {
            LanguageTextBlock.Draw(line);
        }

        _historyShowcaseMeasuredHeight = MathF.Max(72f, MeasurePanelHeight(contentStartY));
    }

    private void DrawHistoryShowcaseHeader(string suffix)
    {
        const float buttonWidth = 112f;
        const float minimumTitleWidth = 120f;
        var style = ImGui.GetStyle();
        var cursorX = ImGui.GetCursorPosX();
        var cursorY = ImGui.GetCursorPosY();
        var buttonX = MathF.Max(
            cursorX + Ui.AccentBlockIndent + minimumTitleWidth,
            ImGui.GetWindowContentRegionMax().X - buttonWidth);

        ImGui.SetCursorPos(new Vector2(buttonX, cursorY));
        if (ImGui.Button($"Show another{suffix}ShowAnotherHistoryShowcaseSample", new Vector2(buttonWidth, 0)))
        {
            PickHistoryShowcase();
        }

        if (_historyShowcaseItem is not { } item) return;

        ImGui.SetCursorPos(new Vector2(cursorX, cursorY));
        Ui.DrawAccentBlock(Ui.ColourCyan, () =>
        {
            ImGui.TextColored(Ui.ColourCyan, item.KindLabel);
            ImGui.SameLine();
            ImGui.PushTextWrapPos(buttonX - style.ItemSpacing.X);
            using (_plugin.TranslationFonts.Ui.Push())
                ImGui.TextUnformatted(BttLookupDisplay.TitleForDisplay(item, _historyShowcaseDisplayName));
            ImGui.TextDisabled(BttLookupDisplay.DisplayId(item.Key));
            ImGui.PopTextWrapPos();
        }, "History showcase");
    }

    private IEnumerable<BttLookupResolvedLine> HistoryShowcaseLines(BttLookupResolvedItem item)
    {
        var clientLanguage = ClientGameTextReader.CurrentLanguage;
        if (item.Lines.FirstOrDefault(line => line.Language == clientLanguage) is { } clientLine)
            yield return clientLine;

        if (_historyShowcaseSecondaryLanguage is { } secondaryLanguage
            && item.Lines.FirstOrDefault(line => line.Language == secondaryLanguage) is { } secondaryLine)
            yield return secondaryLine;
    }

    private static BttLanguage? SelectHistoryShowcaseSecondaryLanguage(BttLookupResolvedItem item, BttLanguage? current)
    {
        var clientLanguage = ClientGameTextReader.CurrentLanguage;
        var candidates = item.Lines
            .Where(line => line.Language != clientLanguage
                && line.Available
                && !string.IsNullOrWhiteSpace(line.Text))
            .Select(static line => line.Language)
            .ToArray();

        if (current is { } language && candidates.Contains(language)) return language;
        return candidates.Length == 0
            ? null
            : candidates[Random.Shared.Next(candidates.Length)];
    }

    private void RefreshHistoryShowcaseItemIfChanged()
    {
        if (_historyShowcaseItem is not { } item) return;

        var generation = _plugin.LookupResolver.Generation(item.Key.Kind);
        if (_historyShowcaseGeneration == generation) return;

        _historyShowcaseItem = _plugin.LookupResolver.Resolve(item.Key);
        _historyShowcaseGeneration = generation;
        _historyShowcaseSecondaryLanguage = SelectHistoryShowcaseSecondaryLanguage(_historyShowcaseItem, _historyShowcaseSecondaryLanguage);
        _historyShowcaseMeasuredHeight = 0;
    }

    private void ResetHistoryShowcase()
    {
        if (_historyShowcaseItem == null) return;

        _historyShowcaseDisplayName = "";
        _historyShowcaseItem = null;
        _historyShowcaseSecondaryLanguage = null;
        _historyShowcaseMeasuredHeight = 0;
        _historyShowcaseGeneration = -1;
        _plugin.LookupResolver.ClearRequirement(BttLookupResolver.ShowcaseConsumer);
    }
}
