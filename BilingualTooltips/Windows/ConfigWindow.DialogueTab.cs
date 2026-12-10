using BilingualTooltips.Modules.Dialogue.Data;
using Dalamud.Interface.Components;
using Miosuke.Configuration;
using Miosuke.UiHelper;

namespace BilingualTooltips.Windows;

public partial class ConfigWindow
{
    private static readonly BttLanguage[] DialogueInputLanguages = [BttLanguage.Auto, .. BttLanguageExtensions.AllLanguages];

    private readonly HotkeyEditor _dialogueOverlayHotkeyEditor = new();

    private void DrawDialogueTab()
    {
        var suffix = $"###{Name}[Dialogue]";
        using var layout = _settingsLayout.Begin("Dialogue", 150f);

        DrawDialogueBehaviourSettings(suffix, layout);

        SectionGap();
        DrawDialogueRenderProfileSettings(suffix, layout);
    }

    private void DrawDialogueBehaviourSettings(string suffix, AlignedSettingsLayout.Scope layout)
    {
        ImGui.TextColored(Ui.ColourCyan, "Behaviour");
        using var table = layout.BeginTable("##BTTDialogueBehaviour");
        if (!table) return;

        SettingsRows.ManagedCheckbox(
            layout,
            "Enable",
            $"{suffix}TalkDialogueEnabled",
            ref _plugin.Config.TalkDialogueEnabled,
            onChanged: enabled =>
            {
                MioConfig.Save();
                _plugin.DialogueHandler.OnTalkDialogueEnabledChanged(enabled);
                _plugin.PackageHandler.OnUsageChanged();
            });

        layout.BeginRow("Input language", Ui.ColourWhiteDim);
        DrawDialogueLanguageCombo(
            $"{suffix}TalkDialogueInputLanguage",
            _plugin.Config.TalkDialogueInputLanguage,
            DialogueInputLanguages,
            value =>
            {
                _plugin.Config.TalkDialogueInputLanguage = value;
                MioConfig.Save();
                _plugin.DialogueHandler.OnTalkDialogueLanguagesChanged();
            });

        layout.BeginRow("Target language", Ui.ColourWhiteDim);
        DrawDialogueLanguageCombo(
            $"{suffix}TalkDialogueTargetLanguage",
            _plugin.Config.TalkDialogueTargetLanguage,
            BttLanguageExtensions.AllLanguages,
            value =>
            {
                _plugin.Config.TalkDialogueTargetLanguage = value;
                MioConfig.Save();
                _plugin.DialogueHandler.OnTalkDialogueLanguagesChanged();
            });

        using var dialogueDisabled = ImRaii.Disabled(!_plugin.Config.TalkDialogueEnabled);
        SettingsRows.ManagedCheckbox(
            layout,
            "Enable overlay",
            $"{suffix}TalkDialogueOverlayEnabled",
            ref _plugin.Config.TalkDialogueOverlayEnabled,
            onChanged: enabled =>
            {
                if (!enabled) _plugin.DialogueTranslationWindow.IsOpen = false;
                MioConfig.Save();
            });

        DrawDialogueOverlayCheckboxRow(
            layout,
            "Show source text",
            $"{suffix}TalkDialogueOverlayShowSourceText",
            ref _plugin.Config.TalkDialogueOverlayShowSourceText,
            DefaultConfig.TalkDialogueOverlayShowSourceText);
        DrawDialogueOverlayCheckboxRow(
            layout,
            "Show match details",
            $"{suffix}TalkDialogueOverlayShowMatchDetails",
            ref _plugin.Config.TalkDialogueOverlayShowMatchDetails,
            DefaultConfig.TalkDialogueOverlayShowMatchDetails);
        DrawDialogueOverlayCheckboxRow(
            layout,
            "Show match warnings",
            $"{suffix}TalkDialogueOverlayShowMatchWarnings",
            ref _plugin.Config.TalkDialogueOverlayShowMatchWarnings,
            DefaultConfig.TalkDialogueOverlayShowMatchWarnings);
        DrawDialogueOverlayCheckboxRow(
            layout,
            "Open automatically",
            $"{suffix}TalkDialogueOpenWindowAutomatically",
            ref _plugin.Config.TalkDialogueOpenWindowAutomatically,
            DefaultConfig.TalkDialogueOpenWindowAutomatically);
        DrawDialogueOverlayCheckboxRow(
            layout,
            "Close automatically",
            $"{suffix}TalkDialogueCloseWindowAutomatically",
            ref _plugin.Config.TalkDialogueCloseWindowAutomatically,
            DefaultConfig.TalkDialogueCloseWindowAutomatically);

        BeginDialogueOverlayChildRow(layout, "Enable shortcut", last: true);
        using (ImRaii.Disabled(!_plugin.Config.TalkDialogueOverlayEnabled))
        {
            if (SettingsControls.ShortcutControls(
                    $"{suffix}TalkDialogueOverlayShortcutEnabled",
                    ref _plugin.Config.TalkDialogueOverlayShortcutEnabled,
                    _dialogueOverlayHotkeyEditor,
                    $"{suffix}TalkDialogueOverlayShortcutHotkey",
                    ref _plugin.Config.TalkDialogueOverlayShortcutHotkey,
                    "Toggles the NPC dialogue overlay.",
                    managed: false))
            {
                MioConfig.Save();
            }
        }
    }

    private void DrawDialogueOverlayCheckboxRow(
        AlignedSettingsLayout.Scope layout,
        string label,
        string id,
        ref bool value,
        bool defaultValue)
    {
        BeginDialogueOverlayChildRow(layout, label, last: false);
        using var disabled = ImRaii.Disabled(!_plugin.Config.TalkDialogueOverlayEnabled);
        if (SettingsControls.DefaultedCheckbox(id, ref value, defaultValue).ValueChanged)
        {
            MioConfig.Save();
        }
    }

    private void BeginDialogueOverlayChildRow(AlignedSettingsLayout.Scope layout, string label, bool last)
    {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        SettingsControls.DrawGroupedChildLabel(layout, label, _plugin.Config.TalkDialogueOverlayEnabled, last);
        ImGui.TableNextColumn();
    }

    private void DrawDialogueRenderProfileSettings(string suffix, AlignedSettingsLayout.Scope layout)
    {
        ImGui.TextColored(Ui.ColourCyan, "Render profile");
        ImGuiComponents.HelpMarker(
            "The player name and gender used in translated dialogue.\n" +
            "Leave both names empty, or choose Current character, to follow the logged-in character.");

        using var table = layout.BeginTable("##BTTDialogueRenderProfile");
        if (!table) return;

        DrawDialogueRenderProfileNameInput(
            layout,
            "First name",
            $"{suffix}TalkDialogueRenderProfileFirstName",
            _plugin.Config.TalkDialogueRenderProfileFirstName,
            DefaultConfig.TalkDialogueRenderProfileFirstName,
            value => _plugin.Config.TalkDialogueRenderProfileFirstName = value);

        DrawDialogueRenderProfileNameInput(
            layout,
            "Last name",
            $"{suffix}TalkDialogueRenderProfileLastName",
            _plugin.Config.TalkDialogueRenderProfileLastName,
            DefaultConfig.TalkDialogueRenderProfileLastName,
            value => _plugin.Config.TalkDialogueRenderProfileLastName = value);

        layout.BeginRow("Gender", Ui.ColourWhiteDim);
        DrawDialogueGenderCombo(
            $"{suffix}TalkDialogueRenderProfileGender",
            _plugin.Config.TalkDialogueRenderProfileGender,
            value =>
            {
                _plugin.Config.TalkDialogueRenderProfileGender = value;
                MioConfig.Save();
                _plugin.DialogueHandler.RefreshCurrentTranslationRendering();
            });
    }

    private void DrawDialogueRenderProfileNameInput(
        AlignedSettingsLayout.Scope layout,
        string label,
        string id,
        string current,
        string defaultValue,
        Action<string> onChanged)
    {
        layout.BeginRow(label, Ui.ColourWhiteDim);

        var value = current;
        if (!SettingsControls.DefaultedInputText(id, ref value, defaultValue, 64, width: 220, managed: true).ValueChanged) return;

        onChanged(value.Trim());
        MioConfig.Save();
        _plugin.DialogueHandler.RefreshCurrentTranslationRendering();
    }

    private static void DrawDialogueGenderCombo(string id, BttDialogueGender current, Action<BttDialogueGender> onChanged)
    {
        ImGui.SetNextItemWidth(220);
        using var background = SettingsControls.PushManagedControlBackground();
        using var combo = ImRaii.Combo(id, current.DisplayName());
        if (!combo) return;

        foreach (var gender in Enum.GetValues<BttDialogueGender>())
        {
            if (ImGui.Selectable(gender.DisplayName(), gender == current) && gender != current)
            {
                onChanged(gender);
            }
        }
    }

    private static void DrawDialogueLanguageCombo(string id, BttLanguage current, BttLanguage[] options, Action<BttLanguage> onChanged)
    {
        ImGui.SetNextItemWidth(220);
        using var background = SettingsControls.PushManagedControlBackground();
        using var combo = ImRaii.Combo(id, current.DisplayName(), ImGuiComboFlags.HeightLargest);
        if (!combo) return;

        foreach (var language in options)
        {
            if (ImGui.Selectable(language.DisplayName(), language == current) && language != current)
            {
                onChanged(language);
            }
        }
    }
}
