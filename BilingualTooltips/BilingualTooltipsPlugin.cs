#pragma warning disable CS8618

using BilingualTooltips.Assets;
using BilingualTooltips.Configuration;
using BilingualTooltips.Modules;
using BilingualTooltips.Modules.Dialogue;
using BilingualTooltips.Modules.Fonts;
using BilingualTooltips.Modules.Lookup;
using BilingualTooltips.Modules.GameText;
using BilingualTooltips.Modules.Ipc;
using BilingualTooltips.Modules.Package;
using BilingualTooltips.Windows;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Game.Command;
using Dalamud.Interface.Style;
using Dalamud.Plugin.Services;
using Miosuke.Configuration;
using Miosuke.Messages;
using Miosuke.UiHelper;
using Miosuke.UserActions;

namespace BilingualTooltips;

public sealed class BilingualTooltipsPlugin : IDalamudPlugin
{
    public static string Name => "BilingualTooltips";
    public static string NameShort => "BTT";
    private const string CommandMainWindow = "/btt";

    // plugin state
    // --------------------------------
    internal static BilingualTooltipsPlugin P;
    internal BilingualTooltipsConfig Config;
    private StyleModel _pluginTheme;
    internal TranslationFonts TranslationFonts { get; private set; }

    // modules
    // --------------------------------
    public TooltipHandler TooltipHandler { get; set; }
    public ContentsFinderHandler ContentsFinderHandler { get; set; }
    public CosmicMissionsHandler CosmicMissionsHandler { get; set; }
    public PackageHandler PackageHandler { get; set; }
    public DialogueStoreProvider DialogueStoreProvider { get; set; }
    public GameTextStoreProvider GameTextStoreProvider { get; set; }
    public DialogueHandler DialogueHandler { get; set; }
    public BttLookupHistoryStore LookupHistory { get; set; }
    public BttLookupResolver LookupResolver { get; set; }
    public GameTextIpc GameTextIpc { get; set; }
    internal PluginChangelog Changelog { get; }

    // windows
    // --------------------------------
    public ConfigWindow ConfigWindow { get; init; }
    public HelpWindow HelpWindow { get; init; }
    public LookupHistoryWindow LookupHistoryWindow { get; init; }
    public SearchWindow SearchWindow { get; init; }
    public DialogueTranslationWindow DialogueTranslationWindow { get; init; }
    public WindowSystem WindowSystem = new("BilingualTooltips");

    private readonly Shortcut _lookupHistoryShortcut = new();
    private readonly Shortcut _searchShortcut = new();
    private readonly Shortcut _dialogueOverlayShortcut = new();

    public BilingualTooltipsPlugin(IDalamudPluginInterface pluginInterface)
    {
        // services and configuration
        // --------------------------------
        Service.Init(pluginInterface);
        MiosukeHelper.Init(pluginInterface, this, $"[{NameShort}] ", null);
        P = this;

        MioConfig.Setup(mainConfigFileName: "main.json");
        BilingualTooltipsConfigMigrator.MigrateIfNeeded(MioConfig.MainConfigFile);
        Config = MioConfig.Init<BilingualTooltipsConfig>();
        LoadTheme();
        TranslationFonts = new TranslationFonts(Config.TooltipRenderingScale);

        Service.Commands.AddHandler(CommandMainWindow, new CommandInfo(OnCommandMainWindow)
        {
            HelpMessage = "main command entry:\n" +
                "└ /btt or /btt help → open the guide.\n" +
                "└ /btt changelog → open the changelog.\n" +
                "└ /btt c|config → toggle the configuration window.\n" +
                "└ /btt ml|history → toggle the lookup history window.\n" +
                "└ /btt search → toggle the search window.\n" +
                "└ /btt dialogue → toggle the NPC dialogue overlay."
        });

        // module startup
        // --------------------------------
        PackageHandler = new PackageHandler(this);
        GameTextStoreProvider = new GameTextStoreProvider(this);
        GameTextStoreProvider.UpdateLanguages();
        TooltipHandler = new TooltipHandler(this);
        TooltipHandler.StartHook();
        ContentsFinderHandler = new ContentsFinderHandler(this);
        ContentsFinderHandler.StartHook();
        CosmicMissionsHandler = new CosmicMissionsHandler(this);
        CosmicMissionsHandler.StartHook();
        DialogueStoreProvider = new DialogueStoreProvider();
        DialogueHandler = new DialogueHandler(this);
        LookupHistory = new BttLookupHistoryStore();
        LookupResolver = new BttLookupResolver(this);
        Changelog = HelpContent.CreateChangelog(this);

        // windows
        // --------------------------------
        ConfigWindow = new ConfigWindow(this);
        HelpWindow = HelpContent.CreateWindow(this);
        LookupHistoryWindow = new LookupHistoryWindow(this);
        SearchWindow = new SearchWindow(this);
        DialogueTranslationWindow = new DialogueTranslationWindow(this);
        WindowSystem.AddWindow(ConfigWindow);
        WindowSystem.AddWindow(HelpWindow);
        WindowSystem.AddWindow(LookupHistoryWindow);
        WindowSystem.AddWindow(SearchWindow);
        WindowSystem.AddWindow(DialogueTranslationWindow);
        DialogueHandler.StartHook();
        GameTextIpc = new GameTextIpc(this);
        PackageHandler.Start();

        // framework hooks
        // --------------------------------
        // keep the windows in cutscenes, dialogue there gets translated too
        Service.PluginInterface.UiBuilder.DisableCutsceneUiHide = true;
        Service.PluginInterface.UiBuilder.Draw += DrawUI;
        Service.PluginInterface.UiBuilder.OpenConfigUi += DrawConfigUI;
        Service.PluginInterface.UiBuilder.OpenMainUi += DrawMainUI;
        Service.Framework.Update += OnFrameUpdate;
    }

    public void Dispose()
    {
        Service.PluginInterface.UiBuilder.Draw -= DrawUI;
        Service.PluginInterface.UiBuilder.OpenConfigUi -= DrawConfigUI;
        Service.PluginInterface.UiBuilder.OpenMainUi -= DrawMainUI;
        Service.Framework.Update -= OnFrameUpdate;
        Service.Commands.RemoveHandler(CommandMainWindow);

        GameTextIpc.Dispose();
        PackageHandler.Dispose();
        WindowSystem.RemoveAllWindows();

        // modules
        Changelog.Dispose();
        TooltipHandler.Dispose();
        ContentsFinderHandler.Dispose();
        CosmicMissionsHandler.Dispose();
        DialogueHandler.Dispose();

        // windows
        ConfigWindow.Dispose();
        HelpWindow.Dispose();
        LookupHistoryWindow.Dispose();
        SearchWindow.Dispose();
        LookupHistory.Flush();
        DialogueStoreProvider.Dispose();
        GameTextStoreProvider.Dispose();

        TranslationFonts.Dispose();
        MiosukeHelper.Dispose();
    }

    public void DrawUI()
    {
        WindowSystem.Draw();
    }

    public void DrawMainUI()
    {
        HelpWindow.OpenGuide();
    }

    public void DrawConfigUI()
    {
        ConfigWindow.Toggle();
    }

    public IDisposable? PushTheme()
    {
        if (!Config.EnableTheme) return null;

        var theme = _pluginTheme;
        theme.Push();
        return new ThemeScope(theme);
    }

    private sealed class ThemeScope(StyleModel theme) : IDisposable
    {
        public void Dispose() => theme.Pop();
    }

    public void RecordLookup(BttLookupKey key, string displayName)
    {
        if (!Config.LookupHistoryEnabled) return;

        if (!Config.LookupHistorySources.HasFlag(SourceFor(key.Kind))) return;

        LookupHistory.Record(key, displayName, Config.LookupHistoryLimit);
    }

    public void LoadTheme()
    {
        var customTheme = Config.CustomTheme.Trim();
        if (string.IsNullOrEmpty(customTheme))
        {
            _pluginTheme = Data.DefaultTheme;
            return;
        }

        try
        {
            _pluginTheme = StyleModel.Deserialize(customTheme)
                ?? throw new InvalidOperationException("Theme deserialised to null.");
        }
        catch (Exception e)
        {
            Config.CustomTheme = "";
            MioConfig.Save();
            _pluginTheme = Data.DefaultTheme;
            Notice.Error($"Your theme override is invalid and has been reset to the bundled theme: {e.Message}");
        }
    }

    public void OnCommandMainWindow(string command, string args)
    {
        switch (args)
        {
            case "" or "help":
                HelpWindow.OpenGuide();
                break;
            case "changelog":
                HelpWindow.OpenChangelog();
                break;
#if DEBUG
            case "changelog preview":
                Changelog.PreviewAnnouncement();
                break;
#endif
            case "config" or "c":
                ConfigWindow.Toggle();
                break;
            case "ml" or "history":
                LookupHistoryWindow.Toggle();
                break;
            case "search":
                SearchWindow.Toggle();
                break;
            case "dialogue" or "dialog":
                if (CanToggleDialogueOverlay) DialogueTranslationWindow.Toggle();
                else Notice.Error("Turn on NPC dialogue and its overlay first.");
                break;
            default:
                Notice.Error("Invalid command argument.");
                break;
        }
    }

    internal bool CanToggleDialogueOverlay => Config is { TalkDialogueEnabled: true, TalkDialogueOverlayEnabled: true };

    public void OnFrameUpdate(IFramework framework)
    {
        Changelog.TryAnnounce();
        LookupHistory.FlushIfDue();
        DialogueHandler.OnFrameUpdate();
        GameTextIpc.OnFrameUpdate();

        _lookupHistoryShortcut.Update(
            Config.LookupHistoryHotkeyEnabled,
            Config.LookupHistoryHotkey,
            WindowSystem,
            LookupHistoryWindow.Toggle);
        _searchShortcut.Update(
            Config.SearchHotkeyEnabled,
            Config.SearchHotkey,
            WindowSystem,
            SearchWindow.Toggle);
        _dialogueOverlayShortcut.Update(
            CanToggleDialogueOverlay && Config.TalkDialogueOverlayShortcutEnabled,
            Config.TalkDialogueOverlayShortcutHotkey,
            WindowSystem,
            DialogueTranslationWindow.Toggle);
    }

    private static BttLookupHistorySource SourceFor(BttLookupKind kind) => kind switch
    {
        BttLookupKind.Item => BttLookupHistorySource.Item,
        BttLookupKind.Action => BttLookupHistorySource.Action,
        BttLookupKind.Content => BttLookupHistorySource.Content,
        BttLookupKind.NpcDialogue => BttLookupHistorySource.NpcDialogue,
        _ => BttLookupHistorySource.None,
    };
}
