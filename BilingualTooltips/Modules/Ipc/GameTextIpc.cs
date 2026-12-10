using BilingualTooltips.Modules.GameText;
using Dalamud.Plugin.Ipc;

namespace BilingualTooltips.Modules.Ipc;

public sealed class GameTextIpc : IDisposable
{
    public const string ConsumerPrefix = "ipc:";
    private const string Prefix = "BilingualTooltips.";

    private readonly BilingualTooltipsPlugin _plugin;
    private readonly ICallGateProvider<object?> _initialized;
    private readonly ICallGateProvider<object?> _disposed;
    private readonly ICallGateProvider<string, string, string[], object?> _requestGameText;
    private readonly ICallGateProvider<string, object?> _releaseGameText;
    private readonly ICallGateProvider<string, string, string, string> _getGameTextState;
    private readonly ICallGateProvider<string, uint, string, string, string?> _getGameText;
    private readonly ICallGateProvider<string, uint[], string, string, string?[]?> _getGameTexts;
    private readonly ICallGateProvider<string[], string[], object?> _gameTextChanged;

    // languages the client doesn't have, only these come from the package
    private readonly BttLanguage[] _packageLanguages;

    private readonly Lock _lock = new();
    private readonly Dictionary<string, Dictionary<string, BttLanguage[]>> _requests = new(StringComparer.Ordinal);
    private readonly HashSet<(string Caller, string Consumer)> _warnedCallers = [];
    private readonly HashSet<string> _loggedFailures = new(StringComparer.Ordinal);
    private readonly Dictionary<BttLanguage, (GameTextLoadState State, GameTextShard? Shard)> _snapshots = [];
    private volatile bool _isDisposed;

    private GameTextStoreProvider Store => _plugin.GameTextStoreProvider;

    public GameTextIpc(BilingualTooltipsPlugin plugin)
    {
        _plugin = plugin;
        _packageLanguages = BttLanguageExtensions.PackageLanguages.Where(static language => !ClientGameTextReader.HasLanguage(language)).ToArray();

        var pi = Service.PluginInterface;
        _initialized = pi.GetIpcProvider<object?>(Prefix + "Initialized");
        _disposed = pi.GetIpcProvider<object?>(Prefix + "Disposed");
        _requestGameText = pi.GetIpcProvider<string, string, string[], object?>(Prefix + "RequestGameText");
        _releaseGameText = pi.GetIpcProvider<string, object?>(Prefix + "ReleaseGameText");
        _getGameTextState = pi.GetIpcProvider<string, string, string, string>(Prefix + "GetGameTextState");
        _getGameText = pi.GetIpcProvider<string, uint, string, string, string?>(Prefix + "GetGameText");
        _getGameTexts = pi.GetIpcProvider<string, uint[], string, string, string?[]?>(Prefix + "GetGameTexts");
        _gameTextChanged = pi.GetIpcProvider<string[], string[], object?>(Prefix + "GameTextChanged");

        _requestGameText.RegisterAction(RequestGameText);
        _releaseGameText.RegisterAction(ReleaseGameText);
        _getGameTextState.RegisterFunc(GetGameTextState);
        _getGameText.RegisterFunc(GetGameText);
        _getGameTexts.RegisterFunc(GetGameTexts);

        UpdateSnapshots(false);
        pi.ActivePluginsChanged += OnActivePluginsChanged;
        // since constructor isn't on the framework thread
        Service.Framework.RunOnFrameworkThread(() =>
        {
            if (!_isDisposed) Send(() => _initialized.SendMessage(), "Initialized");
        });
    }

    public void Dispose()
    {
        _isDisposed = true;
        Service.PluginInterface.ActivePluginsChanged -= OnActivePluginsChanged;
        Send(() => _disposed.SendMessage(), "Disposed");

        _requestGameText.UnregisterAction();
        _releaseGameText.UnregisterAction();
        _getGameTextState.UnregisterFunc();
        _getGameText.UnregisterFunc();
        _getGameTexts.UnregisterFunc();
    }

    public void OnFrameUpdate() => UpdateSnapshots(true);

    // requests
    // --------------------------------
    private void RequestGameText(string consumer, string sheet, string[] languages)
    {
        try
        {
            if (string.IsNullOrEmpty(consumer) || sheet == null || languages == null || !GameTextColumns.HasSheet(sheet)) return;

            CheckCaller(_requestGameText.GetContext(), consumer);
            var wanted = languages
                .Select(ParseLanguage)
                .Where(language => _packageLanguages.Contains(language))
                .Distinct()
                .ToArray();
            lock (_lock)
            {
                if (!_requests.TryGetValue(consumer, out var sheets))
                {
                    sheets = new Dictionary<string, BttLanguage[]>(StringComparer.Ordinal);
                    _requests[consumer] = sheets;
                }

                if (wanted.Length == 0) sheets.Remove(sheet);
                else sheets[sheet] = wanted;
                if (sheets.Count == 0) _requests.Remove(consumer);
                ApplyLocked(consumer);
            }

            _plugin.PackageHandler.OnUsageChanged();
        }
        catch (Exception ex)
        {
            LogFailure(ex, "RequestGameText");
        }
    }

    private void ReleaseGameText(string consumer)
    {
        try
        {
            if (string.IsNullOrEmpty(consumer)) return;

            CheckCaller(_releaseGameText.GetContext(), consumer);
            Release(consumer);
        }
        catch (Exception ex)
        {
            LogFailure(ex, "ReleaseGameText");
        }
    }

    private void Release(string consumer)
    {
        lock (_lock)
        {
            if (!_requests.Remove(consumer)) return;

            ApplyLocked(consumer);
        }

        _plugin.PackageHandler.OnUsageChanged();
    }

    // sheets don't matter yet, a language has all of them in one file
    private void ApplyLocked(string consumer)
    {
        var languages = _requests.GetValueOrDefault(consumer)?.Values.SelectMany(static value => value).Distinct().ToArray() ?? [];
        Store.SetRequirement(ConsumerPrefix + consumer, languages);
    }

    // plugins that unload without releasing
    private void OnActivePluginsChanged(IActivePluginsChangedEventArgs args)
    {
        if (args.Kind != PluginListInvalidationKind.Unloaded) return;

        foreach (var name in args.AffectedInternalNames)
        {
            Release(name);
        }
    }

    // trust consumer, caller is only checked to log a wrong name
    private void CheckCaller(IpcContext? context, string consumer)
    {
        var caller = context?.SourcePlugin?.InternalName;
        if (caller == null || string.Equals(caller, consumer, StringComparison.Ordinal)) return;

        lock (_lock)
        {
            if (!_warnedCallers.Add((caller, consumer))) return;
        }

        Service.Log.Warning($"[Ipc] {caller} requests game text as {consumer}");
    }

    // queries
    // --------------------------------
    private string GetGameTextState(string sheet, string field, string language)
    {
        try
        {
            var parsed = ParseLanguage(language);
            if (sheet == null || field == null || parsed == BttLanguage.Off || !GameTextColumns.TryGet(sheet, field, out _))
                return "Unsupported";
            if (!_packageLanguages.Contains(parsed)) return "Ready";

            return Store.GetState(parsed) switch
            {
                GameTextLoadState.Ready => Store.HasColumn(sheet, field, parsed) == true ? "Ready" : "Unavailable",
                GameTextLoadState.NotLoaded => "NotRequested",
                GameTextLoadState.Loading => "Loading",
                _ => "Unavailable",
            };
        }
        catch (Exception ex)
        {
            LogFailure(ex, "GetGameTextState");
            return "Unavailable";
        }
    }

    private string? GetGameText(string sheet, uint rowId, string field, string language)
    {
        try
        {
            return ReaderFor(sheet, field, language) is { } read ? read(rowId) : null;
        }
        catch (Exception ex)
        {
            LogFailure(ex, "GetGameText");
            return null;
        }
    }

    private string?[]? GetGameTexts(string sheet, uint[] rowIds, string field, string language)
    {
        if (rowIds == null) return null;

        var texts = new string?[rowIds.Length];
        try
        {
            if (ReaderFor(sheet, field, language) is not { } read) return texts;

            for (var index = 0; index < rowIds.Length; index++)
            {
                texts[index] = read(rowIds[index]);
            }
        }
        catch (Exception ex)
        {
            LogFailure(ex, "GetGameTexts");
            Array.Clear(texts);
        }

        return texts;
    }

    private Func<uint, string?>? ReaderFor(string sheet, string field, string language)
    {
        var parsed = ParseLanguage(language);
        if (sheet == null || field == null || parsed == BttLanguage.Off || !GameTextColumns.TryGet(sheet, field, out var column)) return null;

        if (!_packageLanguages.Contains(parsed))
            return rowId => column.Row(rowId) is { } row ? column.ReadClient(row, parsed) : null;
        return rowId => column.Row(rowId) is { } row && Store.TryGet(sheet, field, row, parsed, out var text) ? text : null;
    }

    // change messages
    // --------------------------------
    private void UpdateSnapshots(bool report)
    {
        List<string>? changed = null;
        foreach (var language in _packageLanguages)
        {
            var snapshot = Store.Snapshot(language);
            if (_snapshots.TryGetValue(language, out var last)
                && last.State == snapshot.State
                && ReferenceEquals(last.Shard, snapshot.Shard))
                continue;

            _snapshots[language] = snapshot;
            changed ??= [];
            changed.Add(language.ToPackageCode());
        }

        if (!report || changed == null) return;

        var languages = changed.ToArray();
        // a copy, a subscriber changing it shouldn't break HasSheet
        var sheets = GameTextColumns.Sheets.ToArray();
        Send(() => _gameTextChanged.SendMessage(sheets, languages), "GameTextChanged");
    }

    // helpers
    // --------------------------------
    private static BttLanguage ParseLanguage(string? code) => code == null ? BttLanguage.Off : BttLanguageExtensions.FromPackageCode(code);

    private static void Send(Action send, string name)
    {
        try
        {
            send();
        }
        catch (Exception ex)
        {
            Service.Log.Warning(ex, $"[Ipc] A subscriber of {name} threw");
        }
    }

    private void LogFailure(Exception ex, string name)
    {
        lock (_lock)
        {
            if (!_loggedFailures.Add(name)) return;
        }

        Service.Log.Warning(ex, $"[Ipc] {name} failed");
    }
}
