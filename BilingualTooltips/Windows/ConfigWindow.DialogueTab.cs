using BilingualTooltips.Modules.Dialogue.Data;
using Dalamud.Interface.Components;
using Miosuke.Configuration;
using Miosuke.UiHelper;

namespace BilingualTooltips.Windows;

public partial class ConfigWindow
{
    private readonly HotkeyEditor _dialogueOverlayHotkeyEditor = new();

    private void DrawDialogueTab(float padding)
    {
        var suffix = $"###{Name}[Dialogue]";
        using var layout = BeginSettingsLayout("Dialogue", 150f);

        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + (0.4f * padding * ImGui.GetTextLineHeight()));
        DrawDialogueBehaviourSettings(suffix, layout);

        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + (0.8f * ImGui.GetTextLineHeight()));
        DrawDialogueRenderProfileSettings(suffix, layout);
    }

    private void DrawDialogueBehaviourSettings(string suffix, AlignedSettingsLayout.Scope layout)
    {
        ImGui.TextColored(Ui.ColourCyan, "Behaviour");
        using var table = BeginConfigTable("##BTTDialogueBehaviour", layout);
        if (!table) return;

        layout.BeginRow("Enable", Ui.ColourWhiteDim);
        var talkDialogueEnabled = _plugin.Config.TalkDialogueEnabled;
        if (SettingsControls.ManagedCheckbox($"{suffix}TalkDialogueEnabled", ref talkDialogueEnabled))
        {
            _plugin.Config.TalkDialogueEnabled = talkDialogueEnabled;
            _plugin.Config.Save();
            _plugin.DialogueHandler.OnTalkDialogueEnabledChanged(talkDialogueEnabled);
            _plugin.PackageHandler.OnUsageChanged();
        }

        layout.BeginRow("Input language", Ui.ColourWhiteDim);
        DrawDialogueLanguageCombo(
            $"{suffix}TalkDialogueInputLanguage",
            _plugin.Config.TalkDialogueInputLanguage,
            includeAuto: true,
            managed: true,
            value =>
            {
                _plugin.Config.TalkDialogueInputLanguage = value;
                _plugin.Config.Save();
                _plugin.DialogueHandler.OnTalkDialogueLanguagesChanged();
            });

        layout.BeginRow("Target language", Ui.ColourWhiteDim);
        DrawDialogueLanguageCombo(
            $"{suffix}TalkDialogueTargetLanguage",
            _plugin.Config.TalkDialogueTargetLanguage,
            includeAuto: false,
            managed: true,
            value =>
            {
                _plugin.Config.TalkDialogueTargetLanguage = value;
                _plugin.Config.Save();
                _plugin.DialogueHandler.OnTalkDialogueLanguagesChanged();
            });

        SettingsRows.DefaultedCheckbox(
            layout,
            "Show source text",
            $"{suffix}TalkDialogueOverlayShowSourceText",
            ref _plugin.Config.TalkDialogueOverlayShowSourceText,
            DefaultConfig.TalkDialogueOverlayShowSourceText,
            onChanged: MioConfig.Save);

        SettingsRows.DefaultedCheckbox(
            layout,
            "Show match details",
            $"{suffix}TalkDialogueOverlayShowMatchDetails",
            ref _plugin.Config.TalkDialogueOverlayShowMatchDetails,
            DefaultConfig.TalkDialogueOverlayShowMatchDetails,
            onChanged: MioConfig.Save);

        SettingsRows.DefaultedCheckbox(
            layout,
            "Show match warnings",
            $"{suffix}TalkDialogueOverlayShowMatchWarnings",
            ref _plugin.Config.TalkDialogueOverlayShowMatchWarnings,
            DefaultConfig.TalkDialogueOverlayShowMatchWarnings,
            onChanged: MioConfig.Save);

        layout.BeginRow("Enable overlay", Ui.ColourWhiteDim);
        if (SettingsControls.ManagedCheckbox($"{suffix}TalkDialogueOverlayEnabled", ref _plugin.Config.TalkDialogueOverlayEnabled))
        {
            if (!_plugin.Config.TalkDialogueOverlayEnabled)
            {
                _plugin.DialogueTranslationWindow.IsOpen = false;
            }

            _plugin.Config.Save();
        }

        DrawDialogueOverlayAutoOpenRow(suffix, layout);
        DrawDialogueOverlayAutoCloseRow(suffix, layout);
        DrawDialogueOverlayShortcutRow(suffix, layout);
    }

    private void DrawDialogueOverlayAutoOpenRow(string suffix, AlignedSettingsLayout.Scope layout)
    {
        DrawDialogueOverlayCheckboxChildRow(
            layout,
            "Open automatically",
            $"{suffix}TalkDialogueOpenWindowAutomatically",
            ref _plugin.Config.TalkDialogueOpenWindowAutomatically,
            DefaultConfig.TalkDialogueOpenWindowAutomatically,
            last: false);
    }

    private void DrawDialogueOverlayAutoCloseRow(string suffix, AlignedSettingsLayout.Scope layout)
    {
        DrawDialogueOverlayCheckboxChildRow(
            layout,
            "Close automatically",
            $"{suffix}TalkDialogueCloseWindowAutomatically",
            ref _plugin.Config.TalkDialogueCloseWindowAutomatically,
            DefaultConfig.TalkDialogueCloseWindowAutomatically,
            last: false);
    }

    private void DrawDialogueOverlayShortcutRow(string suffix, AlignedSettingsLayout.Scope layout)
    {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        SettingsControls.DrawGroupedChildLabel(layout, "Enable shortcut", _plugin.Config.TalkDialogueOverlayEnabled, last: true);
        ImGui.TableNextColumn();
        using (ImRaii.Disabled(!_plugin.Config.TalkDialogueOverlayEnabled))
        {
            if (SettingsControls.ShortcutControls(
                    $"{suffix}TalkDialogueOverlayShortcutEnabled",
                    ref _plugin.Config.TalkDialogueOverlayShortcutEnabled,
                    _dialogueOverlayHotkeyEditor,
                    $"{suffix}TalkDialogueOverlayShortcutHotkey",
                    ref _plugin.Config.TalkDialogueOverlayShortcutHotkey,
                    "Toggles the NPC dialogue overlay window."))
            {
                _plugin.Config.Save();
            }
        }
    }

    private void DrawDialogueOverlayCheckboxChildRow(
        AlignedSettingsLayout.Scope layout,
        string label,
        string id,
        ref bool value,
        bool defaultValue,
        bool last)
    {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        SettingsControls.DrawGroupedChildLabel(layout, label, _plugin.Config.TalkDialogueOverlayEnabled, last);
        ImGui.TableNextColumn();
        using (ImRaii.Disabled(!_plugin.Config.TalkDialogueOverlayEnabled))
        {
            if (SettingsControls.DefaultedCheckbox(id, ref value, defaultValue).ValueChanged)
            {
                _plugin.Config.Save();
            }
        }
    }

    private void DrawDialogueRenderProfileSettings(string suffix, AlignedSettingsLayout.Scope layout)
    {
        ImGui.TextColored(Ui.ColourCyan, "Render profile");
        ImGuiComponents.HelpMarker(
            "The player name and gender used in translated dialogue.\n" +
            "Leave both names empty, or choose Current character, to follow the logged-in character.");

        using var table = BeginConfigTable("##BTTDialogueRenderProfile", layout);
        if (!table) return;

        DrawDialogueRenderProfileNameInput(
            layout,
            "First name",
            $"{suffix}TalkDialogueRenderProfileFirstName",
            _plugin.Config.TalkDialogueRenderProfileFirstName,
            DefaultConfig.TalkDialogueRenderProfileFirstName,
            value => _plugin.Config.TalkDialogueRenderProfileFirstName = value,
            managed: true);

        DrawDialogueRenderProfileNameInput(
            layout,
            "Last name",
            $"{suffix}TalkDialogueRenderProfileLastName",
            _plugin.Config.TalkDialogueRenderProfileLastName,
            DefaultConfig.TalkDialogueRenderProfileLastName,
            value => _plugin.Config.TalkDialogueRenderProfileLastName = value,
            managed: true);

        layout.BeginRow("Gender", Ui.ColourWhiteDim);
        DrawDialogueGenderCombo(
            $"{suffix}TalkDialogueRenderProfileGender",
            _plugin.Config.TalkDialogueRenderProfileGender,
            managed: true,
            value =>
            {
                _plugin.Config.TalkDialogueRenderProfileGender = value;
                _plugin.Config.Save();
                _plugin.DialogueHandler.RefreshCurrentTranslationRendering();
            });
    }

    private void DrawDialogueRenderProfileNameInput(
        AlignedSettingsLayout.Scope layout,
        string label,
        string id,
        string current,
        string defaultValue,
        Action<string> onChanged,
        bool managed = false)
    {
        layout.BeginRow(label, Ui.ColourWhiteDim);

        var value = current;
        if (!SettingsControls.DefaultedInputText(id, ref value, defaultValue, 64, width: 220, managed: managed).ValueChanged) return;

        onChanged(value.Trim());
        _plugin.Config.Save();
        _plugin.DialogueHandler.RefreshCurrentTranslationRendering();
    }

    private static void DrawDialogueGenderCombo(
        string id,
        BttDialogueGender current,
        bool managed,
        Action<BttDialogueGender> onChanged)
    {
        ImGui.SetNextItemWidth(220);
        using var background = SettingsControls.PushManagedControlBackground(managed);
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

    private static void DrawDialogueLanguageCombo(
        string id,
        BttLanguage current,
        bool includeAuto,
        bool managed,
        Action<BttLanguage> onChanged)
    {
        var options = Enum.GetValues<BttLanguage>()
            .Where(type => includeAuto || type != BttLanguage.Auto)
            .ToArray();
        var popupHeight = ImGui.GetTextLineHeightWithSpacing() * options.Length
            + (ImGui.GetStyle().WindowPadding.Y * 2)
            + ImGui.GetStyle().FramePadding.Y;

        ImGui.SetNextItemWidth(220);
        ImGui.SetNextWindowSizeConstraints(new Vector2(220, popupHeight), new Vector2(320, popupHeight));
        using var background = SettingsControls.PushManagedControlBackground(managed);
        if (!ImGui.BeginCombo(id, current.DisplayName())) return;

        foreach (var type in options)
        {
            if (ImGui.Selectable(type.DisplayName(), type == current) && type != current)
            {
                onChanged(type);
            }
        }

        ImGui.EndCombo();
    }
}
