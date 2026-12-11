using BilingualTooltips.Configuration;
using BilingualTooltips.Modules.Lookup;
using Miosuke.Configuration;
using Miosuke.UiHelper;

namespace BilingualTooltips.Windows;

public partial class ConfigWindow
{
    private readonly HotkeyEditor _lookupHistoryHotkeyEditor = new();

    private void DrawHistoryTab()
    {
        var suffix = $"###{Name}[History]";
        using var layout = _settingsLayout.Begin("History", 145f);

        DrawLookupHistorySettings(suffix, layout);

        SectionGap();
        DrawHistoryShowcaseSettings(suffix, layout);
    }

    private void DrawLookupHistorySettings(string suffix, AlignedSettingsLayout.Scope layout)
    {
        ImGui.TextColored(Ui.ColourCyan, "Lookup history");

        using var table = layout.BeginTable("##BTTLookupHistory");
        if (!table) return;

        SettingsRows.ManagedCheckbox(
            layout,
            "Enable",
            $"{suffix}LookupHistoryEnabled",
            ref _plugin.Config.LookupHistoryEnabled,
            onChanged: _ => MioConfig.Save());

        DrawLookupHistoryActionsRow(suffix, layout);

        var limit = SettingsRows.DefaultedInputInt(
            layout,
            "Max entries",
            $"{suffix}LookupHistoryLimit",
            ref _plugin.Config.LookupHistoryLimit,
            DefaultConfig.LookupHistoryLimit,
            managed: true,
            onChanged: () =>
            {
                _plugin.Config.LookupHistoryLimit = Math.Clamp(
                    _plugin.Config.LookupHistoryLimit,
                    BilingualTooltipsConfig.LookupHistoryLimitMin,
                    BilingualTooltipsConfig.LookupHistoryLimitMax);
                MioConfig.Save();
            });
        if (limit.DeactivatedAfterEdit || limit.Reset)
        {
            _plugin.LookupHistory.Prune(_plugin.Config.LookupHistoryLimit);
        }

        layout.BeginRow("Sources", Ui.ColourWhiteDim);
        DrawLookupHistorySourceCheckbox(BttLookupHistorySource.Item, suffix);
        ImGui.SameLine();
        DrawLookupHistorySourceCheckbox(BttLookupHistorySource.Action, suffix);
        ImGui.SameLine();
        DrawLookupHistorySourceCheckbox(BttLookupHistorySource.Content, suffix);
        ImGui.SameLine();
        DrawLookupHistorySourceCheckbox(BttLookupHistorySource.NpcDialogue, suffix);

        SettingsRows.ShortcutControls(
            layout,
            "Enable shortcut",
            $"{suffix}LookupHistoryHotkeyEnabled",
            ref _plugin.Config.LookupHistoryHotkeyEnabled,
            _lookupHistoryHotkeyEditor,
            $"{suffix}LookupHistoryHotkey",
            ref _plugin.Config.LookupHistoryHotkey,
            "Toggles the lookup history window and refreshes the selected entry.",
            onChanged: MioConfig.Save,
            managed: false);
    }

    private void DrawLookupHistoryActionsRow(string suffix, AlignedSettingsLayout.Scope layout)
    {
        layout.BeginRow("Actions", Ui.ColourWhiteDim);
        if (ImGui.Button($"{(_plugin.LookupHistoryWindow.IsOpen ? "Hide" : "Show")} history window{suffix}ToggleHistory"))
        {
            _plugin.LookupHistoryWindow.Toggle();
        }

        ImGui.SameLine();
        if (ImGui.Button($"Clear history{suffix}ClearHistory"))
        {
            _plugin.LookupHistory.Clear();
        }
    }

    private void DrawHistoryShowcaseSettings(string suffix, AlignedSettingsLayout.Scope layout)
    {
        ImGui.TextColored(Ui.ColourCyan, "History showcase");

        using var table = layout.BeginTable("##BTTLookupHistoryShowcase");
        if (!table) return;

        using var disabled = ImRaii.Disabled(!_plugin.Config.LookupHistoryEnabled);
        SettingsRows.DefaultedCheckbox(
            layout,
            "Show on General tab",
            $"{suffix}LookupHistoryShowcaseEnabled",
            ref _plugin.Config.LookupHistoryShowcaseEnabled,
            DefaultConfig.LookupHistoryShowcaseEnabled,
            onChanged: MioConfig.Save);
    }

    private void DrawLookupHistorySourceCheckbox(BttLookupHistorySource source, string suffix)
    {
        var label = BttLookupDisplay.SourceLabel(source);
        var enabled = _plugin.Config.LookupHistorySources.HasFlag(source);
        var defaultEnabled = DefaultConfig.LookupHistorySources.HasFlag(source);
        if (!SettingsControls.DefaultedCheckbox($"{label}{suffix}LookupHistorySource{source}", ref enabled, defaultEnabled).ValueChanged) return;

        if (enabled)
        {
            _plugin.Config.LookupHistorySources |= source;
        }
        else
        {
            _plugin.Config.LookupHistorySources &= ~source;
        }

        MioConfig.Save();
    }
}
