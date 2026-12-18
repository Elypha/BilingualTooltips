using System.IO;
using Miosuke.Configuration;
using Miosuke.UiHelper;

namespace BilingualTooltips.Windows;

internal static class HelpContent
{
    private static readonly Dictionary<string, string> ChangelogWebLinks = new()
    {
        ["IPC.md"] = "https://github.com/Elypha/BilingualTooltips/blob/master/IPC.md",
    };

    private static readonly Version LastVersionWithoutChangelog = new(1, 9, 0, 0);

    private static readonly string[] SupportIntro =
    [
        "Thanks for being interested in testing this niche plugin!",
        "Feedback and bug reports are welcome.",
    ];

    private static readonly HelpSupportLink[] SupportLinks =
    [
        new(
            "Discord",
            "https://discord.com/invite/holdshift",
            "The official Dalamud Discord server. Best for quick questions, screenshots and test feedback. Use plugin-help-forum > Bilingual Tooltips on the server, or PM @elypha."),
        new(
            "GitHub Issues",
            "https://github.com/Elypha/BilingualTooltips/issues",
            "Report a bug, request a feature or check existing issues."),
    ];

    public static PluginChangelog CreateChangelog(BilingualTooltipsPlugin plugin) =>
        new(
            ReadResource("BilingualTooltips.CHANGELOG.md"),
            LastVersionWithoutChangelog,
            chatLinkCommandId: 1,
            onOpenChangelog: () => plugin.HelpWindow.OpenChangelog(),
            webLinks: ChangelogWebLinks);

    public static HelpWindow CreateWindow(BilingualTooltipsPlugin plugin)
    {
        HelpGuide[] guides =
        [
            LoadGuide(plugin, "en", "English", "GUIDE.md"),
            LoadGuide(plugin, "ja", "日本語", "GUIDE.ja.md"),
            LoadGuide(plugin, "zh", "简体中文", "GUIDE.zh-Hans.md"),
        ];

        return new HelpWindow(
            "BilingualTooltips Help",
            plugin.TranslationFonts.Ui,
            guides,
            plugin.Changelog,
            onOpenConfig: () =>
            {
                plugin.ConfigWindow.IsOpen = true;
                plugin.ConfigWindow.BringToFront();
            },
            drawSupport: () => HelpWindow.DrawSupportSection(SupportIntro, SupportLinks),
            pushTheme: plugin.PushTheme,
            initialLanguage: plugin.Config.GuideLanguage,
            onLanguageChanged: code =>
            {
                plugin.Config.GuideLanguage = code;
                MioConfig.Save();
            });
    }

    private static HelpGuide LoadGuide(BilingualTooltipsPlugin plugin, string code, string name, string file)
    {
        var view = new GuideView(ReadResource($"BilingualTooltips.{file}"));
        var commands = BuildCommands(code);
        var commandsIntro = Pick(
            code,
            "Configure shortcuts under Tooltips, Search, History and NPC dialogue. They work while typing in BTT's own windows, and stay out of the way when you're typing in game chat or other plugins.",
            "ショートカットは Tooltips、Search、History、NPC dialogue の各タブで設定できます。BTTのウィンドウ内で入力しているときはそのまま使え、ゲームのチャット欄や他のプラグインに入力しているときは邪魔をしません。",
            "快捷键分别在 Tooltips、Search、History 和 NPC dialogue 页签里设置。在 BTT 自己的窗口里输入文字时快捷键照常生效，而在游戏聊天框或其他插件输入框打字时不会误触。");
        var commandsText = new HelpCommandsText(
            Pick(code, "Disabled", "無効", "未启用"),
            Pick(code, "Hold {0}", "{0} を押し続ける", "按住 {0}"));
        var cuesText = new HelpInterfaceCuesText(
            ManagedDescription: Pick(
                code,
                HelpInterfaceCuesText.Default.ManagedDescription,
                "ほんのり茶色（キャメル色）が付いた設定項目は、変更するとデータ読み込みや画面更新などの処理が裏で動く目印です。",
                "控件带有一层浅驼色底色时，表示改动它会在后台触发相应操作，例如加载数据或刷新界面。"),
            ModifiedDescription: Pick(
                code,
                HelpInterfaceCuesText.Default.ModifiedDescription,
                "薄い青色の枠線が付いた項目は、初期値から変更されています。右クリックで初期値に戻せます。",
                "控件外围出现浅蓝色边框时，表示这项设置已经偏离默认值，右键点击即可恢复默认。"));

        view.AddSection(Pick(code, "Commands and shortcuts", "コマンドとショートカット", "命令与快捷键"), () =>
        {
            var config = plugin.Config;
            HelpWindow.DrawCommandsSection(
                commands,
                commandsIntro,
                [
                    new HelpShortcut("Tooltips", config.TooltipShortcutEnabled, config.TooltipShortcutHotkey, Hold: true),
                    new HelpShortcut("Search", config.SearchHotkeyEnabled, config.SearchHotkey),
                    new HelpShortcut("History", config.LookupHistoryHotkeyEnabled, config.LookupHistoryHotkey),
                    new HelpShortcut("NPC dialogue", plugin.CanToggleDialogueOverlay && config.TalkDialogueOverlayShortcutEnabled, config.TalkDialogueOverlayShortcutHotkey),
                ],
                commandsText);
        });
        view.AddSection(Pick(code, "Interface cues", "設定画面の目印", "界面标识"), () => HelpWindow.DrawInterfaceCuesSection(cuesText));
        return new HelpGuide(code, name, view);
    }

    private static HelpCommand[] BuildCommands(string code) =>
    [
        new("/btt, /btt help", Pick(code, "Open this guide", "このガイドを開く", "打开本指南")),
        new("/btt changelog", Pick(code, "Open the update history", "更新履歴を開く", "打开更新日志")),
        new("/btt c, /btt config", Pick(code, "Toggle settings", "設定ウィンドウを開閉する", "开关设置窗口")),
        new("/btt search", Pick(code, "Toggle search", "検索ウィンドウを開閉する", "开关搜索窗口")),
        new("/btt history, /btt ml", Pick(code, "Toggle lookup history", "履歴ウィンドウを開閉する", "开关查询历史窗口")),
        new("/btt dialogue", Pick(code, "Toggle the NPC dialogue overlay", "NPCのセリフウィンドウを開閉する", "开关 NPC 对话浮窗")),
    ];

    private static string Pick(string code, string en, string ja, string zh) => code switch
    {
        "ja" => ja,
        "zh" => zh,
        _ => en,
    };

    private static string ReadResource(string name)
    {
        using var reader = new StreamReader(typeof(HelpContent).Assembly.GetManifestResourceStream(name)!);
        return reader.ReadToEnd();
    }
}
