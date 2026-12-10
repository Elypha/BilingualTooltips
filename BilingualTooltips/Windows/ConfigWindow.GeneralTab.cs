using Dalamud.Interface.Components;
using Miosuke.Configuration;
using Miosuke.UiHelper;

namespace BilingualTooltips.Windows;

public partial class ConfigWindow
{
    private void DrawGeneralTab()
    {
        var suffix = $"###{Name}[General]";
        using var layout = _settingsLayout.Begin("General", 120f);

        DrawHistoryShowcase(suffix);

        SectionGap();
        ImGui.TextColored(Ui.ColourCyan, "Appearance");

        using var table = layout.BeginTable("##BTTGeneralAppearance");
        if (!table) return;

        SettingsRows.ManagedCheckbox(
            layout,
            "Use plugin theme",
            $"{suffix}EnableTheme",
            ref _plugin.Config.EnableTheme,
            onChanged: _ => MioConfig.Save());
        ImGuiComponents.HelpMarker(
            "Enabled: all BilingualTooltips windows use the plugin theme, the override below or the bundled theme if it's empty.\n" +
            "Disabled: windows use your current Dalamud theme.");

        DrawCustomThemeRow(layout, suffix);
    }

    private void DrawCustomThemeRow(AlignedSettingsLayout.Scope layout, string suffix)
    {
        layout.BeginRow("Theme override string", Ui.ColourWhiteDim);

        var theme = _plugin.Config.CustomTheme;
        var hadOverride = !string.Equals(theme, DefaultConfig.CustomTheme, StringComparison.Ordinal);
        var result = SettingsControls.DefaultedInputText(
            $"{suffix}CustomTheme",
            ref theme,
            DefaultConfig.CustomTheme,
            65536,
            "Bundled plugin theme is used",
            -1,
            managed: true);
        if (result.ValueChanged)
        {
            _plugin.Config.CustomTheme = theme;
            MioConfig.Save();
        }

        if (result.DeactivatedAfterEdit
            || (result.ValueChanged && hadOverride && string.Equals(theme, DefaultConfig.CustomTheme, StringComparison.Ordinal)))
        {
            _plugin.LoadTheme();
        }

        ImGuiComponents.HelpMarker(
            "Optional. Paste a Miosuke theme string here.\n" +
            "Leave empty to use the bundled plugin theme.");
    }
}
