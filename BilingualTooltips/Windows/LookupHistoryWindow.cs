using System.Globalization;
using BilingualTooltips.Modules.Lookup;
using Miosuke.UiHelper;

namespace BilingualTooltips.Windows;

public sealed class LookupHistoryWindow : Window, IDisposable
{
    private readonly BilingualTooltipsPlugin _plugin;

    private IDisposable? _theme;
    private BttLookupKey? _selectedKey;
    private BttLookupKey? _resolvedKey;
    private BttLookupResolvedItem? _resolvedItem;
    private int _resolvedGeneration = -1;
    private bool _copyMode;

    public LookupHistoryWindow(BilingualTooltipsPlugin plugin) : base("Lookup history###Lookup History")
    {
        _plugin = plugin;
        Size = new Vector2(860, 600);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public void Dispose()
    {
        ClearDataRequirement();
    }

    public override void OnOpen()
    {
        SelectExistingEntry(_plugin.LookupHistory.Entries);
        RefreshSelected();
    }

    public override void OnClose()
    {
        ClearDataRequirement();
    }

    public override void PreDraw() => _theme = _plugin.PushTheme();

    public override void PostDraw()
    {
        _theme?.Dispose();
        _theme = null;
    }

    public override void Draw()
    {
        var entries = _plugin.LookupHistory.Entries;
        SelectExistingEntry(entries);
        if (_resolvedKey != _selectedKey || (_selectedKey != null && _resolvedGeneration != _plugin.LookupResolver.Generation(_selectedKey.Kind)))
            RefreshSelected();
        DrawToolbar(entries);
        ImGui.Separator();

        var availableHeight = ImGui.GetContentRegionAvail().Y;
        using var table = ImRaii.Table(
            "##LookupHistoryLayout",
            2,
            ImGuiTableFlags.Resizable | ImGuiTableFlags.BordersInnerV,
            new Vector2(-1, availableHeight));
        if (!table) return;

        ImGui.TableSetupColumn("History", ImGuiTableColumnFlags.WidthFixed, 260f);
        ImGui.TableSetupColumn("Details", ImGuiTableColumnFlags.WidthStretch);

        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        DrawHistoryList(entries);
        ImGui.TableNextColumn();
        DrawSelectedDetails(entries);
    }

    private void DrawToolbar(IReadOnlyList<BttLookupHistoryEntry> entries)
    {
        if (ImGui.Button("Refresh"))
        {
            RefreshSelected();
        }

        ImGui.SameLine();
        ImGui.Checkbox("Copy mode", ref _copyMode);

        ImGui.SameLine();
        if (ImGui.Button("Clear history"))
        {
            _plugin.LookupHistory.Clear();
            _selectedKey = null;
            RefreshSelected();
        }

        ImGui.SameLine();
        ImGui.TextDisabled($"{entries.Count}/{_plugin.Config.LookupHistoryLimit}");
    }

    private void DrawHistoryList(IReadOnlyList<BttLookupHistoryEntry> entries)
    {
        if (entries.Count == 0)
        {
            ImGui.TextWrapped("No lookup history yet.");
            return;
        }

        using var child = ImRaii.Child("##LookupHistoryEntries", new Vector2(-1, -1), false);
        if (!child) return;

        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(entries.Count);
        while (clipper.Step())
        {
            for (var i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
            {
                DrawHistoryEntry(entries[i]);
            }
        }

        clipper.Destroy();
    }

    private void DrawHistoryEntry(BttLookupHistoryEntry entry)
    {
        using var font = _plugin.TranslationFonts.Ui.Push();
        var selected = entry.Key == _selectedKey;
        var displayName = entry.DisplayName;
        var displayId = BttLookupDisplay.DisplayId(entry.Key);
        var start = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        var lineHeight = ImGui.GetTextLineHeight();
        var style = ImGui.GetStyle();
        var padding = new Vector2(4f, 2f);
        var rowHeight = (lineHeight * 2f) + style.ItemSpacing.Y + (padding.Y * 2f);

        ImGui.InvisibleButton($"##LookupHistoryEntry:{displayId}", new Vector2(width, rowHeight));
        var hovered = ImGui.IsItemHovered();
        if (ImGui.IsItemClicked())
        {
            _selectedKey = entry.Key;
            RefreshSelected();
        }

        var end = start + new Vector2(width, rowHeight);
        var drawList = ImGui.GetWindowDrawList();
        if (selected || hovered)
        {
            var colour = ImGui.GetColorU32(selected ? ImGuiCol.Header : ImGuiCol.HeaderHovered);
            drawList.AddRectFilled(start, end, colour, 2f);
        }

        var textPosition = start + padding;
        var disabledColour = ImGui.GetColorU32(ImGuiCol.TextDisabled);
        drawList.AddText(textPosition, ImGui.GetColorU32(ImGuiCol.Text), displayName);
        drawList.AddText(
            textPosition + new Vector2(ImGui.CalcTextSize(displayName).X + 4f, 0f),
            disabledColour,
            $" ({entry.Count})");
        drawList.AddText(
            textPosition + new Vector2(0f, lineHeight + style.ItemSpacing.Y),
            disabledColour,
            displayId);

        if (hovered)
        {
            ImGui.SetTooltip($"{displayName}\n{displayId}");
        }

        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + (0.25f * lineHeight));
    }

    private void DrawSelectedDetails(IReadOnlyList<BttLookupHistoryEntry> entries)
    {
        if (_selectedKey == null || entries.FirstOrDefault(entry => entry.Key == _selectedKey) is not { } selectedEntry)
        {
            ImGui.TextWrapped("Select a history entry to review it.");
            return;
        }

        if (_resolvedItem is not { } item) return;

        DrawSelectedHeader(item, selectedEntry);

        using var child = ImRaii.Child("##LookupHistoryDetails", new Vector2(-1, -1), false);
        if (!child) return;

        foreach (var line in item.Lines)
        {
            LanguageTextBlock.Draw(line);

            if (_copyMode && line.Available)
            {
                ImGui.SetCursorPosX(ImGui.GetCursorPosX() + Ui.AccentBlockIndent);
                if (ImGui.SmallButton($"Copy {line.Language.DisplayName()}##{item.Key}:{line.Language}"))
                {
                    ImGui.SetClipboardText(line.Text);
                }

                ImGui.SetCursorPosY(ImGui.GetCursorPosY() + (0.2f * ImGui.GetTextLineHeight()));
            }
        }
    }

    private void DrawSelectedHeader(BttLookupResolvedItem item, BttLookupHistoryEntry entry)
    {
        using var font = _plugin.TranslationFonts.Ui.Push();
        var timeText = entry.LastSeenAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        var timeX = ImGui.GetWindowContentRegionMax().X - ImGui.CalcTextSize(timeText).X;
        var startY = ImGui.GetCursorPosY();

        ImGui.PushTextWrapPos(timeX - ImGui.GetStyle().ItemSpacing.X);
        ImGui.TextColored(Ui.ColourCyan, item.KindLabel);
        ImGui.SameLine();
        ImGui.TextWrapped(BttLookupDisplay.TitleForDisplay(item, entry.DisplayName));
        ImGui.PopTextWrapPos();
        var afterTitlePosition = ImGui.GetCursorPos();

        ImGui.SetCursorPos(new Vector2(timeX, startY));
        ImGui.TextDisabled(timeText);

        ImGui.SetCursorPos(afterTitlePosition);
        ImGui.TextDisabled(BttLookupDisplay.DisplayId(item.Key));

        if (_copyMode && ImGui.Button("Copy all"))
        {
            ImGui.SetClipboardText(BuildCopyText(item));
        }

        ImGui.Separator();
    }

    private void SelectExistingEntry(IReadOnlyList<BttLookupHistoryEntry> entries)
    {
        if (_selectedKey != null && entries.Any(entry => entry.Key == _selectedKey)) return;

        _selectedKey = entries.Count == 0 ? null : entries[0].Key;
    }

    private void RefreshSelected()
    {
        if (_selectedKey == null)
        {
            _resolvedKey = null;
            _resolvedItem = null;
            _resolvedGeneration = -1;
            ClearDataRequirement();
            return;
        }

        _plugin.LookupResolver.SetRequirement(BttLookupResolver.HistoryConsumer, _selectedKey.Kind);
        _resolvedGeneration = _plugin.LookupResolver.Generation(_selectedKey.Kind);
        _resolvedItem = _plugin.LookupResolver.Resolve(_selectedKey);
        _resolvedKey = _selectedKey;
    }

    private void ClearDataRequirement() => _plugin.LookupResolver.ClearRequirement(BttLookupResolver.HistoryConsumer);

    private static string BuildCopyText(BttLookupResolvedItem item)
    {
        var builder = new StringBuilder();
        builder.AppendLine(item.KindLabel);
        if (!string.IsNullOrWhiteSpace(item.Subtitle))
        {
            builder.AppendLine(item.Subtitle);
        }

        foreach (var line in item.Lines.Where(static line => line.Available))
        {
            builder.AppendLine();
            builder.AppendLine(line.Language.DisplayName());
            builder.AppendLine(line.Text);
        }

        return builder.ToString().TrimEnd();
    }
}
