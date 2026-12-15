using System.IO;
using BilingualTooltips.Modules.Fonts;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Interface.ImGuiSeStringRenderer;
using Miosuke.Configuration;
using Miosuke.Extensions;
using Miosuke.UiHelper;

namespace BilingualTooltips.Windows;

public sealed partial class HelpWindow
{
    private sealed record Guide(string Code, string Name, GuideView View)
    {
        public readonly string MenuLabel = $"{TranslationFonts.LanguageIcon}  {Name}  {TranslationFonts.CaretIcon}###GuideLanguageMenu";

        public string Text(string en, string ja, string zh) => Code switch
        {
            "ja" => ja,
            "zh" => zh,
            _ => en,
        };
    }

    private readonly Guide[] _guides;
    private Guide _guide;

    private Guide LoadGuide(string code, string name, string file)
    {
        using var reader = new StreamReader(typeof(HelpWindow).Assembly.GetManifestResourceStream($"BilingualTooltips.{file}")!);
        var view = new GuideView(reader.ReadToEnd());
        var guide = new Guide(code, name, view);
        view.AddSection(guide.Text("Commands and shortcuts", "コマンドとショートカット", "命令与快捷键"), DrawCommands);
        view.AddSection(guide.Text("Interface cues", "設定画面の目印", "界面标识"), DrawInterfaceCues);
        return guide;
    }

    private void DrawGuideLanguage()
    {
        const string popupId = "##GuideLanguage";
        var bar = ImGui.GetCurrentContext().CurrentTabBar;
        var cursor = ImGui.GetCursorScreenPos();
        var right = bar.BarRect.Max.X;
        var available = right - bar.BarRect.Min.X - bar.WidthAllTabs - ImGui.GetStyle().ItemSpacing.X;
        var label = _guide.MenuLabel;
        var width = ButtonWidth(label);
        if (width > available)
        {
            label = $"{TranslationFonts.LanguageIcon} {TranslationFonts.CaretIcon}###GuideLanguageMenu";
            width = ButtonWidth(label);
        }

        var fits = width <= available;
        ImGui.SetCursorScreenPos(new Vector2(right - width, fits ? bar.BarRect.Min.Y : cursor.Y));
        using (ImRaii.PushColor(ImGuiCol.Button, Vector4.Zero))
        {
            if (ImGui.Button(label)) ImGui.OpenPopup(popupId);
        }
        if (ImGui.IsItemHovered()) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        if (fits) ImGui.SetCursorScreenPos(cursor);

        ImGui.SetNextWindowPos(ImGui.GetItemRectMax(), ImGuiCond.Appearing, new Vector2(1, 0));
        using var popup = ImRaii.Popup(popupId);
        if (!popup) return;
        foreach (var guide in _guides)
        {
            if (!ImGui.Selectable(guide.Name, guide == _guide) || guide == _guide) continue;
            _guide = guide;
            _plugin.Config.GuideLanguage = guide.Code;
            MioConfig.Save();
        }

        static float ButtonWidth(string label) => ImGui.CalcTextSize(label, true).X + 2 * ImGui.GetStyle().FramePadding.X;
    }

    private static void DrawGuideText(string text) =>
        ImGuiHelpers.CompileSeStringWrapped(text, new SeStringDrawParams { LineHeight = 1.2f });

    private void DrawCommands()
    {
        var em = ImGui.GetFontSize();
        var wide = ImGui.GetContentRegionAvail().X >= 25 * em;
        var descriptionX = ImGui.GetCursorPosX() + 11 * em;
        var config = _plugin.Config;

        Command("/btt, /btt help", _guide.Text("Open this guide", "このガイドを開く", "打开本指南"));
        Command("/btt changelog", _guide.Text("Open the update history", "更新履歴を開く", "打开更新日志"));
        Command("/btt c, /btt config", _guide.Text("Toggle settings", "設定ウィンドウを開閉する", "开关设置窗口"));
        Command("/btt search", _guide.Text("Toggle search", "検索ウィンドウを開閉する", "开关搜索窗口"));
        Command("/btt history, /btt ml", _guide.Text("Toggle lookup history", "履歴ウィンドウを開閉する", "开关查询历史窗口"));
        Command("/btt dialogue", _guide.Text("Toggle the NPC dialogue overlay", "NPCのセリフウィンドウを開閉する", "开关 NPC 对话浮窗"));

        ImGui.Dummy(new Vector2(0, em * 0.55f));
        DrawGuideText(_guide.Text(
            "Configure shortcuts under Tooltips, Search, History and NPC dialogue. They work while typing in BTT's own windows, and stay out of the way when you're typing in game chat or other plugins.",
            "ショートカットは Tooltips、Search、History、NPC dialogue の各タブで設定できます。BTTのウィンドウ内で入力しているときはそのまま使え、ゲームのチャット欄や他のプラグインに入力しているときは邪魔をしません。",
            "快捷键分别在 Tooltips、Search、History 和 NPC dialogue 页签里设置。在 BTT 自己的窗口里输入文字时快捷键照常生效，而在游戏聊天框或其他插件输入框打字时不会误触。"));
        ImGui.Spacing();
        Shortcut("Tooltips", config.TooltipShortcutEnabled, config.TooltipShortcutHotkey, hold: true);
        Shortcut("Search", config.SearchHotkeyEnabled, config.SearchHotkey);
        Shortcut("History", config.LookupHistoryHotkeyEnabled, config.LookupHistoryHotkey);
        Shortcut("NPC dialogue", _plugin.CanToggleDialogueOverlay && config.TalkDialogueOverlayShortcutEnabled, config.TalkDialogueOverlayShortcutHotkey);

        void Command(string command, string description)
        {
            ImGui.TextColored(Ui.ColourAccentLight, command);
            if (wide) ImGui.SameLine(descriptionX);
            DrawGuideText(description);
        }

        void Shortcut(string label, bool enabled, VirtualKey[] keys, bool hold = false)
        {
            ImGui.TextUnformatted(label);
            if (wide) ImGui.SameLine(descriptionX);
            if (!enabled)
            {
                ImGui.TextDisabled(_guide.Text("Disabled", "無効", "未启用"));
                return;
            }

            var text = keys.HotkeyToString();
            if (hold) text = string.Format(_guide.Text("Hold {0}", "{0} を押し続ける", "按住 {0}"), text);
            ImGui.TextWrapped(text);
        }
    }

    private void DrawInterfaceCues()
    {
        var em = ImGui.GetFontSize();
        var wide = ImGui.GetContentRegionAvail().X >= 21 * em;
        DrawCuePreview("Ordinary", null, null);
        if (wide) ImGui.SameLine(0, em * 0.5f);
        DrawCuePreview("Managed", SettingsControls.ManagedControlBackgroundColour, null);
        if (wide) ImGui.SameLine(0, em * 0.5f);
        DrawCuePreview("Modified", null, SettingsControls.ModifiedInputBorderColour);
        ImGui.Spacing();
        DrawGuideText(_guide.Text(
            "A warm camel tint on a control means changing it also triggers an action behind the scenes, such as loading data or refreshing the UI.",
            "ほんのり茶色（キャメル色）が付いた設定項目は、変更するとデータ読み込みや画面更新などの処理が裏で動く目印です。",
            "控件带有一层浅驼色底色时，表示改动它会在后台触发相应操作，例如加载数据或刷新界面。"));
        ImGui.Spacing();
        DrawGuideText(_guide.Text(
            "A light blue outline means you've changed a setting from its default. Right-click it to reset.",
            "薄い青色の枠線が付いた項目は、初期値から変更されています。右クリックで初期値に戻せます。",
            "控件外围出现浅蓝色边框时，表示这项设置已经偏离默认值，右键点击即可恢复默认。"));
    }

    private static void DrawCuePreview(string label, Vector4? backgroundColour, Vector4? borderColour)
    {
        var frameHeight = ImGui.GetFrameHeight();
        var size = new Vector2(6.5f * ImGui.GetFontSize(), frameHeight);
        var position = ImGui.GetCursorScreenPos();
        var drawList = ImGui.GetWindowDrawList();
        var style = ImGui.GetStyle();
        var background = backgroundColour ?? style.Colors[(int)ImGuiCol.FrameBg];
        var border = borderColour ?? style.Colors[(int)ImGuiCol.Border];
        var borderThickness = borderColour.HasValue ? 1f : 0f;

        drawList.AddRectFilled(
            position,
            position + size,
            ImGui.GetColorU32(background),
            style.FrameRounding);
        if (borderThickness > 0)
        {
            drawList.AddRect(
                position,
                position + size,
                ImGui.GetColorU32(border),
                style.FrameRounding,
                ImDrawFlags.None,
                borderThickness);
        }

        var textSize = ImGui.CalcTextSize(label);
        drawList.AddText(
            position + new Vector2(style.FramePadding.X, (frameHeight - textSize.Y) * 0.5f),
            ImGui.GetColorU32(Ui.ColourWhite),
            label);
        ImGui.Dummy(size);
    }
}
