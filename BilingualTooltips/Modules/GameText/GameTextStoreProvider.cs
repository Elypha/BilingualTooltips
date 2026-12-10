using System.IO;
using BilingualTooltips.Modules.Lookup;
using BilingualTooltips.Modules.Package;

namespace BilingualTooltips.Modules.GameText;

public enum GameTextLoadState
{
    NotLoaded,
    Loading,
    Ready,
    PackageMissing,
    Failed,
}

public sealed class GameTextStoreProvider : IDisposable
{
    public const string ItemsConsumer = "items";
    public const string ActionsConsumer = "actions";
    public const string NamesConsumer = "names";

    private readonly BilingualTooltipsPlugin _plugin;
    private readonly Lock _lock = new();
    private readonly Dictionary<string, int> _requirements = new(StringComparer.Ordinal);
    private Dictionary<BttLanguage, GameTextShard> _shards = [];
    private int _languageMask;
    private int _version;
    private int _generation;
    private GameTextLoadState _state;
    private bool _disposed;

    public GameTextStoreProvider(BilingualTooltipsPlugin plugin)
    {
        _plugin = plugin;
    }

    public int Generation => Volatile.Read(ref _generation);

    // lookup windows don't count
    public bool IsInUse
    {
        get
        {
            lock (_lock)
            {
                return _requirements.Keys.Any(static consumer =>
                    consumer is not (BttLookupResolver.HistoryConsumer or BttLookupResolver.ShowcaseConsumer));
            }
        }
    }

    public GameTextLoadState GetState(BttLanguage language)
    {
        lock (_lock)
        {
            return StateLocked(language);
        }
    }

    internal (GameTextLoadState State, GameTextShard? Shard) Snapshot(BttLanguage language)
    {
        lock (_lock)
        {
            return (StateLocked(language), _shards.GetValueOrDefault(language));
        }
    }

    public bool TryGet(string sheet, string field, uint rowId, BttLanguage language, out string text)
    {
        text = "";
        return GetShard(language)?.TryGet(sheet, field, rowId, out text) == true;
    }

    // null while the language isn't loaded
    public bool? HasColumn(string sheet, string field, BttLanguage language) => GetShard(language)?.HasColumn(sheet, field);

    public void UpdateLanguages()
    {
        var config = _plugin.Config;
        SetRequirement(ItemsConsumer, [config.LanguageItemTooltipName, config.LanguageItemTooltipDescription]);
        SetRequirement(ActionsConsumer, [config.LanguageActionTooltipName, config.LanguageActionTooltipDescription]);
        SetRequirement(NamesConsumer, [config.GameUiNameLanguage, config.CosmicMissionNameLanguage]);
    }

    public IReadOnlyList<LoadedData> Loaded()
    {
        lock (_lock)
        {
            var rows = new List<LoadedData>();
            foreach (var language in BttLanguageExtensions.PackageLanguages)
            {
                var bit = LanguageBit(language);
                var usedBy = _requirements.Where(pair => (pair.Value & bit) != 0).Select(pair => pair.Key).ToArray();
                if (usedBy.Length == 0) continue;

                var state = StateLocked(language) switch
                {
                    GameTextLoadState.Ready => "Loaded",
                    GameTextLoadState.Loading => "Loading data",
                    GameTextLoadState.PackageMissing => "No resource package installed",
                    GameTextLoadState.Failed => "Failed to load game text",
                    _ => "Not loaded",
                };
                rows.Add(new LoadedData("Game text", language, state, usedBy));
            }

            return rows;
        }
    }

    // client languages never come from the package
    public void SetRequirement(string consumer, IEnumerable<BttLanguage> languages)
    {
        var mask = languages
            .Where(static language => !ClientGameTextReader.HasLanguage(language))
            .Aggregate(0, (current, language) => current | LanguageBit(language));
        lock (_lock)
        {
            if (_disposed) return;
            if (mask == 0)
            {
                if (!_requirements.Remove(consumer)) return;
            }
            else
            {
                if (_requirements.TryGetValue(consumer, out var current) && current == mask) return;
                _requirements[consumer] = mask;
            }

            var combined = _requirements.Values.Aggregate(0, (current, value) => current | value);
            if (combined == _languageMask) return;
            _languageMask = combined;
            PrepareLocked();
        }
    }

    public void ClearRequirement(string consumer) => SetRequirement(consumer, []);

    public void Invalidate()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _shards = [];
            PrepareLocked();
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
            _version++;
            _requirements.Clear();
            _shards = [];
            _state = GameTextLoadState.NotLoaded;
            Interlocked.Increment(ref _generation);
        }
    }

    private GameTextShard? GetShard(BttLanguage language)
    {
        lock (_lock)
        {
            return _shards.GetValueOrDefault(language);
        }
    }

    private GameTextLoadState StateLocked(BttLanguage language)
    {
        if (_shards.ContainsKey(language)) return GameTextLoadState.Ready;
        return (_languageMask & LanguageBit(language)) != 0 ? _state : GameTextLoadState.NotLoaded;
    }

    private void PrepareLocked()
    {
        var version = ++_version;
        Interlocked.Increment(ref _generation);
        var languages = BttLanguageExtensions.PackageLanguages.Where(language => (_languageMask & LanguageBit(language)) != 0).ToArray();
        _shards = _shards.Where(pair => languages.Contains(pair.Key)).ToDictionary();
        if (languages.Length == 0)
        {
            _state = GameTextLoadState.NotLoaded;
            return;
        }

        if (languages.All(_shards.ContainsKey))
        {
            _state = GameTextLoadState.Ready;
            return;
        }

        var existing = new Dictionary<BttLanguage, GameTextShard>(_shards);
        _state = GameTextLoadState.Loading;
        _ = Task.Run(() => Prepare(version, languages, existing));
    }

    private void Prepare(int version, BttLanguage[] languages, Dictionary<BttLanguage, GameTextShard> shards)
    {
        try
        {
            if (!File.Exists(PackagePaths.InstalledInfo))
            {
                Complete(version, [], GameTextLoadState.PackageMissing);
                return;
            }

            foreach (var language in languages)
            {
                lock (_lock)
                {
                    if (_disposed || version != _version) return;
                }

                if (shards.ContainsKey(language)) continue;
                var data = PackageFiles.Read(PackagePaths.TextsFile(language));
                shards.Add(language, data == null ? GameTextShard.Empty : GameTextShard.Load(data));
            }

            Complete(version, shards, GameTextLoadState.Ready);
        }
        catch (Exception ex)
        {
            Complete(version, [], GameTextLoadState.Failed);
            Service.Log.Warning(ex, "[GameText] Failed to load game text");
        }
    }

    private void Complete(int version, Dictionary<BttLanguage, GameTextShard> shards, GameTextLoadState state)
    {
        lock (_lock)
        {
            if (_disposed || version != _version) return;
            _shards = shards;
            _state = state;
            Interlocked.Increment(ref _generation);
        }
    }

    private static int LanguageBit(BttLanguage language) => BttLanguageExtensions.PackageLanguages.Contains(language) ? 1 << (int)language : 0;
}
