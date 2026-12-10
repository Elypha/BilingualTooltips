#pragma warning disable CS8618

using System.Runtime.InteropServices;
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

    // windows
    // --------------------------------
    public ConfigWindow ConfigWindow { get; init; }
    public LookupHistoryWindow LookupHistoryWindow { get; init; }
    public SearchWindow SearchWindow { get; init; }
    public DialogueTranslationWindow DialogueTranslationWindow { get; init; }
    public WindowSystem WindowSystem = new("BilingualTooltips");

    private bool _lookupHistoryHotkeyIdle = true;
    private bool _searchHotkeyIdle = true;
    private bool _dialogueOverlayHotkeyIdle = true;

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
        TranslationFonts = new TranslationFonts();

        Service.Commands.AddHandler(CommandMainWindow, new CommandInfo(OnCommandMainWindow)
        {
            HelpMessage = "main command entry:\n" +
                "└ /btt → open the help page.\n" +
                "└ /btt c|config → open the configuration window.\n" +
                "└ /btt ml|history → open the lookup history window.\n" +
                "└ /btt search → open the search window.\n" +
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

        // windows
        // --------------------------------
        ConfigWindow = new ConfigWindow(this);
        LookupHistoryWindow = new LookupHistoryWindow(this);
        SearchWindow = new SearchWindow(this);
        DialogueTranslationWindow = new DialogueTranslationWindow(this);
        WindowSystem.AddWindow(ConfigWindow);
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
        TooltipHandler.Dispose();
        ContentsFinderHandler.Dispose();
        CosmicMissionsHandler.Dispose();
        DialogueHandler.Dispose();

        // windows
        ConfigWindow.Dispose();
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
        ConfigWindow.OpenHelp();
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
            case "":
                ConfigWindow.OpenHelp();
                break;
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

    private bool CanToggleDialogueOverlay => Config is { TalkDialogueEnabled: true, TalkDialogueOverlayEnabled: true };

    public void OnFrameUpdate(IFramework framework)
    {
        LookupHistory.FlushIfDue();
        DialogueHandler.OnFrameUpdate();
        GameTextIpc.OnFrameUpdate();

        ProcessShortcut(
            Config.LookupHistoryHotkeyEnabled,
            Config.LookupHistoryHotkey,
            ref _lookupHistoryHotkeyIdle,
            LookupHistoryWindow.Toggle);
        ProcessShortcut(
            Config.SearchHotkeyEnabled,
            Config.SearchHotkey,
            ref _searchHotkeyIdle,
            SearchWindow.Toggle);
        ProcessShortcut(
            CanToggleDialogueOverlay && Config.TalkDialogueOverlayShortcutEnabled,
            Config.TalkDialogueOverlayShortcutHotkey,
            ref _dialogueOverlayHotkeyIdle,
            DialogueTranslationWindow.Toggle);
    }

    private static void ProcessShortcut(bool enabled, VirtualKey[] hotkey, ref bool idle, Action trigger)
    {
        if (!enabled)
        {
            idle = true;
            return;
        }

        if (idle)
        {
            if (!Hotkey.IsActive(hotkey)) return;

            trigger();
            idle = false;
        }

        // KeyState is cleared below, so ask windows whether the keys are still down
        if (!IsPhysicallyHeld(hotkey))
        {
            idle = true;
            return;
        }

        SuppressGameInput(hotkey);
    }

    private static bool IsPhysicallyHeld(VirtualKey[] hotkey) =>
        hotkey.All(static key => (GetAsyncKeyState((int)key) & 0x8000) != 0);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);

    // stop the game from using the same key too, e.g. a hotbar slot on it
    // framework update runs before the game reads KeyState, so clear it every frame while held
    private static void SuppressGameInput(VirtualKey[] hotkey)
    {
        foreach (var key in hotkey)
        {
            if (key is VirtualKey.CONTROL or VirtualKey.MENU or VirtualKey.SHIFT) continue;

            Service.KeyState[key] = false;
        }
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
