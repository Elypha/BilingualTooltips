using Miosuke.Configuration;
using Miosuke.UiHelper;

namespace BilingualTooltips.Windows;

public partial class ConfigWindow
{
    private readonly HotkeyEditor _searchHotkeyEditor = new();

    private void DrawSearchTab()
    {
        var suffix = $"###{Name}[Search]";
        using var layout = _settingsLayout.Begin("Search", 145f);

        ImGui.TextColored(Ui.ColourCyan, "Search");

        using var table = layout.BeginTable("##BTTSearch");
        if (!table) return;

        layout.BeginRow("Actions", Ui.ColourWhiteDim);
        if (ImGui.Button($"{(_plugin.SearchWindow.IsOpen ? "Hide" : "Show")} search window{suffix}ToggleSearch"))
        {
            _plugin.SearchWindow.Toggle();
        }

        SettingsRows.ShortcutControls(
            layout,
            "Enable shortcut",
            $"{suffix}SearchHotkeyEnabled",
            ref _plugin.Config.SearchHotkeyEnabled,
            _searchHotkeyEditor,
            $"{suffix}SearchHotkey",
            ref _plugin.Config.SearchHotkey,
            "Toggles the search window.",
            onChanged: MioConfig.Save,
            managed: false);
    }
}
