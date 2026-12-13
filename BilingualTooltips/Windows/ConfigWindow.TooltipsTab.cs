using BilingualTooltips.Modules;
using Dalamud.Interface.Components;
using Miosuke.Configuration;
using Miosuke.UiHelper;

namespace BilingualTooltips.Windows;

public partial class ConfigWindow
{
    private static readonly int[] TooltipScales = [0, 60, 80, 90, 100, 110, 120, 125, 130, 140, 150, 160, 175, 180, 200, 250, 300];
    private readonly HotkeyEditor _tooltipShortcutHotkeyEditor = new();

    private void DrawTooltipsTab()
    {
        var suffix = $"###{Name}[Tooltips]";
        using var layout = _settingsLayout.Begin("Tooltips", 170f);

        DrawItemTooltipSettings(suffix, layout);

        SectionGap();
        DrawActionTooltipSettings(suffix, layout);

        SectionGap();
        DrawTooltipBehaviourSettings(suffix, layout);

        SectionGap();
        DrawTooltipAppearanceSettings(suffix, layout);
    }

    private void DrawTooltipBehaviourSettings(string suffix, AlignedSettingsLayout.Scope layout)
    {
        ImGui.TextColored(Ui.ColourCyan, "Behaviour");

        using var table = layout.BeginTable("##BTTTooltipBehaviour");
        if (!table) return;

        SettingsRows.ShortcutControls(
            layout,
            "Enable shortcut",
            $"{suffix}TooltipShortcutEnabled",
            ref _plugin.Config.TooltipShortcutEnabled,
            _tooltipShortcutHotkeyEditor,
            $"{suffix}TooltipShortcutHotkey",
            ref _plugin.Config.TooltipShortcutHotkey,
            "When enabled, tooltip translations are shown only while this shortcut is held.",
            onChanged: () =>
            {
                if (_plugin.Config.TooltipShortcutEnabled) _plugin.TooltipHandler.ReleaseAllCurrent();
                MioConfig.Save();
            });
    }

    private void DrawItemTooltipSettings(string suffix, AlignedSettingsLayout.Scope layout)
    {
        ImGui.TextColored(Ui.ColourCyan, "Item tooltip");
        ImGuiComponents.HelpMarker("Additional language shown on item tooltips. Languages and items your client doesn't have are read from the resource package.");

        using var table = layout.BeginTable("##BTTItemTooltip");
        if (!table) return;

        DrawGameTextLanguageRow(
            layout,
            "Name",
            $"{suffix}LanguageItemTooltipName",
            _plugin.Config.LanguageItemTooltipName,
            value =>
            {
                _plugin.Config.LanguageItemTooltipName = value;
                MioConfig.Save();
                UpdateGameTextLanguages();
                if (value == BttLanguage.Off)
                {
                    _plugin.TooltipHandler.ReleaseCurrent(TooltipDetailAddon.ItemDetail, TooltipDetailParts.Name);
                }
            });

        DrawGameTextLanguageRow(
            layout,
            "Description",
            $"{suffix}LanguageItemTooltipDescription",
            _plugin.Config.LanguageItemTooltipDescription,
            value =>
            {
                _plugin.Config.LanguageItemTooltipDescription = value;
                MioConfig.Save();
                UpdateGameTextLanguages();
                if (value == BttLanguage.Off)
                {
                    _plugin.TooltipHandler.ReleaseCurrent(TooltipDetailAddon.ItemDetail, TooltipDetailParts.Description);
                }
            });
    }

    private void DrawActionTooltipSettings(string suffix, AlignedSettingsLayout.Scope layout)
    {
        ImGui.TextColored(Ui.ColourCyan, "Action tooltip");
        ImGuiComponents.HelpMarker(
            "Additional language shown on actions, traits, general actions, minions, and mounts.\n" +
            "Translations are raw game text; unsupported expressions can still produce odd or missing text.");

        using var table = layout.BeginTable("##BTTActionTooltip");
        if (!table) return;

        DrawGameTextLanguageRow(
            layout,
            "Name",
            $"{suffix}LanguageActionTooltipName",
            _plugin.Config.LanguageActionTooltipName,
            value =>
            {
                _plugin.Config.LanguageActionTooltipName = value;
                MioConfig.Save();
                UpdateGameTextLanguages();
                if (value == BttLanguage.Off)
                {
                    _plugin.TooltipHandler.ReleaseCurrent(TooltipDetailAddon.ActionDetail, TooltipDetailParts.Name);
                }
            });

        DrawGameTextLanguageRow(
            layout,
            "Description",
            $"{suffix}LanguageActionTooltipDescription",
            _plugin.Config.LanguageActionTooltipDescription,
            value =>
            {
                _plugin.Config.LanguageActionTooltipDescription = value;
                MioConfig.Save();
                UpdateGameTextLanguages();
                if (value == BttLanguage.Off)
                {
                    _plugin.TooltipHandler.ReleaseCurrent(TooltipDetailAddon.ActionDetail, TooltipDetailParts.Description);
                }
            });
    }

    private void DrawTooltipScale(string id)
    {
        static string Label(int scale) => scale == 0 ? "Auto" : $"{scale}%";

        ref var current = ref _plugin.Config.TooltipRenderingScale;
        ImGui.SetNextItemWidth(160);
        using var combo = ImRaii.Combo(id, Label(current), ImGuiComboFlags.HeightLargest);
        if (!combo) return;

        foreach (var scale in TooltipScales)
        {
            if (!ImGui.Selectable(Label(scale), scale == current) || scale == current) continue;
            current = scale;
            MioConfig.Save();
        }
    }

    private void DrawTooltipAppearanceSettings(string suffix, AlignedSettingsLayout.Scope layout)
    {
        ImGui.TextColored(Ui.ColourCyan, "Tooltip appearance");

        using var table = layout.BeginTable("##BTTTooltipAppearance");
        if (!table) return;

        layout.BeginRow("Rendering scale", Ui.ColourWhiteDim);
        DrawTooltipScale($"{suffix}TooltipRenderingScale");
        ImGuiComponents.HelpMarker(
            "Auto follows the game's global UI scale. If you scale tooltips separately, select their scale here. Reload the plugin to apply changes.");
        SettingsRows.DefaultedInputInt(
            layout,
            "Item name colour",
            $"{suffix}ItemNameColourKey",
            ref _plugin.Config.ItemNameColourKey,
            DefaultConfig.ItemNameColourKey,
            onChanged: MioConfig.Save);
        SettingsControls.DrawUiColourKeyHelpMarker();
        SettingsRows.DefaultedInputInt(
            layout,
            "Item description colour",
            $"{suffix}ItemDescriptionColourKey",
            ref _plugin.Config.ItemDescriptionColourKey,
            DefaultConfig.ItemDescriptionColourKey,
            onChanged: MioConfig.Save);
        SettingsControls.DrawUiColourKeyHelpMarker();
        SettingsRows.DefaultedInputInt(
            layout,
            "Action name colour",
            $"{suffix}ActionNameColourKey",
            ref _plugin.Config.ActionNameColourKey,
            DefaultConfig.ActionNameColourKey,
            onChanged: MioConfig.Save);
        SettingsControls.DrawUiColourKeyHelpMarker();
        SettingsRows.DefaultedInputInt(
            layout,
            "Action description colour",
            $"{suffix}ActionDescriptionColourKey",
            ref _plugin.Config.ActionDescriptionColourKey,
            DefaultConfig.ActionDescriptionColourKey,
            onChanged: MioConfig.Save);
        SettingsControls.DrawUiColourKeyHelpMarker();
        SettingsRows.DefaultedInputFloat(
            layout,
            "Item native name Y",
            $"{suffix}OffsetItemNameNative",
            ref _plugin.Config.OffsetItemNameNative,
            DefaultConfig.OffsetItemNameNative,
            onChanged: MioConfig.Save);
        SettingsRows.DefaultedInputFloat(
            layout,
            "Item translation Y",
            $"{suffix}OffsetItemNameTranslation",
            ref _plugin.Config.OffsetItemNameTranslation,
            DefaultConfig.OffsetItemNameTranslation,
            onChanged: MioConfig.Save);
        SettingsRows.DefaultedInputFloat(
            layout,
            "Action native name Y",
            $"{suffix}OffsetActionNameNative",
            ref _plugin.Config.OffsetActionNameNative,
            DefaultConfig.OffsetActionNameNative,
            onChanged: MioConfig.Save);
        SettingsRows.DefaultedInputFloat(
            layout,
            "Action translation Y",
            $"{suffix}OffsetActionNameTranslation",
            ref _plugin.Config.OffsetActionNameTranslation,
            DefaultConfig.OffsetActionNameTranslation,
            onChanged: MioConfig.Save);
        SettingsRows.DefaultedInputUShort(
            layout,
            "Name max width",
            $"{suffix}TooltipNameMaxLineWidth",
            ref _plugin.Config.TooltipNameMaxLineWidth,
            DefaultConfig.TooltipNameMaxLineWidth,
            onChanged: MioConfig.Save);
        ImGuiComponents.HelpMarker(
            "Maximum width in pixels for item, action, minion, and mount names before horizontal compression.");
        SettingsRows.DefaultedInputFloat(
            layout,
            "Divider gap before",
            $"{suffix}TooltipDescriptionDividerGapBefore",
            ref _plugin.Config.TooltipDescriptionDividerGapBefore,
            DefaultConfig.TooltipDescriptionDividerGapBefore,
            onChanged: MioConfig.Save);
        SettingsRows.DefaultedInputFloat(
            layout,
            "Divider gap after",
            $"{suffix}TooltipDescriptionDividerGapAfter",
            ref _plugin.Config.TooltipDescriptionDividerGapAfter,
            DefaultConfig.TooltipDescriptionDividerGapAfter,
            onChanged: MioConfig.Save);
        ImGuiComponents.HelpMarker(
            "Additional pixels before and after the divider below translated descriptions. Minimum value is 0.");
    }
}
