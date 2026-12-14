using System.IO;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Utility;
using Miosuke.Configuration;
using Miosuke.UiHelper;

namespace BilingualTooltips.Modules;

internal sealed class Changelog : IDisposable
{
    private const string ProgressFile = "changelog.json";
    private const ushort TagColour = 34;
    private const ushort MessageColour = 33;
    private const ushort CommandColour = 24;
    private const ushort LinkColour = 31;
    private static readonly Dictionary<string, string> WebLinks = new()
    {
        ["IPC.md"] = "https://github.com/Elypha/BilingualTooltips/blob/master/IPC.md",
    };

    private static readonly Version LastVersionWithoutChangelog = new(1, 9, 0, 0);
    private static readonly ConditionFlag[] Busy =
    [
        ConditionFlag.InCombat, ConditionFlag.OccupiedInCutSceneEvent,
        ConditionFlag.WatchingCutscene, ConditionFlag.WatchingCutscene78,
        ConditionFlag.BetweenAreas, ConditionFlag.BetweenAreas51, ConditionFlag.LoggingOut,
    ];

    private sealed record Progress(Version LastRead, Version? LastAnnounced = null) : IMioConfig;

    private readonly ChangelogView _view;
    private readonly DalamudLinkPayload _link;
    private Progress _progress;
    private (Version Version, string Message)? _pending;
    private long? _announceAfter;

    public IEnumerable<string> Headings => _view.Headings;
    public bool HasUnread => _view.LatestVersion > _progress.LastRead;

    public Changelog(BilingualTooltipsPlugin plugin)
    {
        using var reader = new StreamReader(typeof(Changelog).Assembly.GetManifestResourceStream("BilingualTooltips.CHANGELOG.md")!);
        _view = new ChangelogView(reader.ReadToEnd(), WebLinks.ContainsKey);

        _progress = LoadProgress();
        var since = _progress.LastAnnounced > _progress.LastRead ? _progress.LastAnnounced : _progress.LastRead;
        _pending = _view.LatestAnnouncementAfter(since);
        _link = Service.Chat.AddChatLinkHandler(1, (_, _) => plugin.HelpWindow.OpenChangelog());
    }

    public void Dispose() => Service.Chat.RemoveChatLinkHandler(_link.CommandId);

    private Progress LoadProgress()
    {
        var path = Path.Combine(MioConfig.ConfigDirectory, ProgressFile);
        if (File.Exists(path))
        {
            try
            {
                if (MioConfig.ConfigIo.Deserialize<Progress>(File.ReadAllBytes(path)) is { LastRead: not null } saved)
                    return saved;
            }
            catch (Exception ex)
            {
                Service.Log.Warning(ex, "Couldn't read changelog progress.");
            }
            return new Progress(_view.LatestVersion);
        }

        var upgrading = File.Exists(MioConfig.MainConfigFile) || Service.PluginInterface.Reason == PluginLoadReason.Update;
        var initial = new Progress(upgrading ? LastVersionWithoutChangelog : _view.LatestVersion);
        initial.Save(ProgressFile, async: false);
        return initial;
    }

    public void BeginVisit()
    {
        _view.BeginVisit(_progress.LastRead);
        if (!HasUnread) return;

        _pending = null;
        _progress = _progress with { LastRead = _view.LatestVersion };
        _progress.Save(ProgressFile, async: false);
    }

    public void Draw(IFontHandle headingFont) => _view.Draw(headingFont, OpenLink);

    private static void OpenLink(string target)
    {
        if (WebLinks.TryGetValue(target, out var url)) Util.OpenLink(url);
    }

    public void TryAnnounce()
    {
        if (_pending is not { } update) return;
        if (!Service.ClientState.IsLoggedIn || Service.GameGui.GameUiHidden || Service.Condition.Any(Busy))
        {
            _announceAfter = null;
            return;
        }

        _announceAfter ??= Environment.TickCount64 + 10_000;
        if (Environment.TickCount64 < _announceAfter) return;

        PrintAnnouncement(update.Message);
        _pending = null;
        _progress = _progress with { LastAnnounced = update.Version };
        _progress.Save(ProgressFile, async: false);
    }

#if DEBUG
    public void PreviewAnnouncement()
    {
        if (_view.LatestAnnouncementAfter(new Version()) is { } update) PrintAnnouncement(update.Message);
    }
#endif

    private void PrintAnnouncement(string text)
    {
        var parts = text.Split('`');
        var message = new SeStringBuilder();
        for (var i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length > 0)
                message.AddUiForeground(parts[i], i % 2 == 0 ? MessageColour : CommandColour);
        }

        message.AddText(" ").Add(_link).AddUiForeground("[What's new?]", LinkColour).Add(RawPayload.LinkTerminator);
        Service.Chat.Print(message.Build(), Name, TagColour);
    }
}
