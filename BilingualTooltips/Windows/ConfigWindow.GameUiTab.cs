using Dalamud.Interface.Components;
using Miosuke.Configuration;
using Miosuke.UiHelper;

namespace BilingualTooltips.Windows;

public partial class ConfigWindow
{
    private void DrawGameUiTab()
    {
        var suffix = $"###{Name}[GameUI]";
        using var layout = _settingsLayout.Begin("GameUI", 150f);

        DrawGameUiTextSettings(suffix, layout);

        SectionGap();
        DrawGameUiAppearanceSettings(suffix, layout);
    }

    private void DrawGameUiTextSettings(string suffix, AlignedSettingsLayout.Scope layout)
    {
        ImGui.TextColored(Ui.ColourCyan, "Duty finder names");
        ImGuiComponents.HelpMarker("Additional language shown in duty finder and related duty windows.");

        using (var table = layout.BeginTable("##BTTDutyFinderText"))
        {
            if (!table) return;

            DrawGameTextLanguageRow(
                layout,
                "Name",
                $"{suffix}GameUiNameLanguage",
                _plugin.Config.GameUiNameLanguage,
                value =>
                {
                    _plugin.Config.GameUiNameLanguage = value;
                    MioConfig.Save();
                    UpdateGameTextLanguages();
                    if (value == BttLanguage.Off) _plugin.ContentsFinderHandler.ReleaseAllCurrent();
                });
        }

        SubsectionGap();
        ImGui.TextColored(Ui.ColourCyan, "Cosmic mission names");
        ImGuiComponents.HelpMarker("Additional language shown in Cosmic Exploration mission windows.");

        using (var table = layout.BeginTable("##BTTCosmicMissionText"))
        {
            if (!table) return;

            DrawGameTextLanguageRow(
                layout,
                "Name",
                $"{suffix}CosmicMissionNameLanguage",
                _plugin.Config.CosmicMissionNameLanguage,
                value =>
                {
                    _plugin.Config.CosmicMissionNameLanguage = value;
                    MioConfig.Save();
                    UpdateGameTextLanguages();
                    if (value == BttLanguage.Off) _plugin.CosmicMissionsHandler.ReleaseAllCurrent();
                });
        }
    }

    private void DrawGameUiAppearanceSettings(string suffix, AlignedSettingsLayout.Scope layout)
    {
        ImGui.TextColored(Ui.ColourCyan, "Duty finder name appearance");

        using (var table = layout.BeginTable("##BTTDutyFinderAppearance"))
        {
            if (!table) return;

            SettingsRows.DefaultedInputInt(
                layout,
                "Name colour",
                $"{suffix}GameUiNameColourKey",
                ref _plugin.Config.GameUiNameColourKey,
                DefaultConfig.GameUiNameColourKey,
                onChanged: MioConfig.Save);
            SettingsControls.DrawUiColourKeyHelpMarker();
            SettingsRows.DefaultedInputFloat(
                layout,
                "Native name Y",
                $"{suffix}OffsetGameUiNameNative",
                ref _plugin.Config.OffsetGameUiNameNative,
                DefaultConfig.OffsetGameUiNameNative,
                onChanged: MioConfig.Save);
            SettingsRows.DefaultedInputFloat(
                layout,
                "Translation Y",
                $"{suffix}OffsetGameUiNameTranslation",
                ref _plugin.Config.OffsetGameUiNameTranslation,
                DefaultConfig.OffsetGameUiNameTranslation,
                onChanged: MioConfig.Save);
        }

        SubsectionGap();
        ImGui.TextColored(Ui.ColourCyan, "Cosmic mission name appearance");

        using (var table = layout.BeginTable("##BTTCosmicMissionAppearance"))
        {
            if (!table) return;

            SettingsRows.DefaultedInputInt(
                layout,
                "Name colour",
                $"{suffix}CosmicMissionNameColourKey",
                ref _plugin.Config.CosmicMissionNameColourKey,
                DefaultConfig.CosmicMissionNameColourKey,
                onChanged: MioConfig.Save);
            SettingsControls.DrawUiColourKeyHelpMarker();
            SettingsRows.DefaultedInputFloat(
                layout,
                "Native name Y",
                $"{suffix}OffsetCosmicMissionNameNative",
                ref _plugin.Config.OffsetCosmicMissionNameNative,
                DefaultConfig.OffsetCosmicMissionNameNative,
                onChanged: MioConfig.Save);
            SettingsRows.DefaultedInputFloat(
                layout,
                "Translation Y",
                $"{suffix}OffsetCosmicMissionNameTranslation",
                ref _plugin.Config.OffsetCosmicMissionNameTranslation,
                DefaultConfig.OffsetCosmicMissionNameTranslation,
                onChanged: MioConfig.Save);
        }
    }
}
