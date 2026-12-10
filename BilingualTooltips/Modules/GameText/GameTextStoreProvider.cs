using System.IO;
using BilingualTooltips.Modules.Lookup;
using BilingualTooltips.Modules.Package;
using BilingualTooltips.Modules.Search;

namespace BilingualTooltips.Modules.GameText;

public sealed class GameTextStoreProvider : IDisposable
{
    public const string ItemsConsumer = "items";
    public const string ActionsConsumer = "actions";
    public const string NamesConsumer = "names";

    private readonly BilingualTooltipsPlugin _plugin;
    private readonly Lock _lock = new();
    private readonly Dictionary<string, int> _requirements = new(StringComparer.Ordinal);
    private Dictionary<BttLanguage, GameTextShard> _shards = [];
    private HashSet<BttLanguage> _failed = [];
    private bool _packageMissing;
    private int _languageMask;
    private int _version;
    private int _generation;
    private bool _disposed;

    public GameTextStoreProvider(BilingualTooltipsPlugin plugin)
    {
        _plugin = plugin;
    }

    public int Generation => Volatile.Read(ref _generation);

    public bool IsInUse
    {
        get
        {
            lock (_lock)
            {
                return _requirements.Keys.Any(static consumer =>
                    consumer is not (BttLookupResolver.HistoryConsumer or BttLookupResolver.ShowcaseConsumer or GameTextSearch.Consumer));
            }
        }
    }

    public PackageDataState GetState(BttLanguage language)
    {
        lock (_lock)
        {
            return StateLocked(language);
        }
    }

    internal (PackageDataState State, GameTextShard? Shard) Snapshot(BttLanguage language)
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
            foreach (var language in BttLanguageExtensions.AllLanguages)
            {
                var bit = LanguageBit(language);
                var usedBy = _requirements.Where(pair => (pair.Value & bit) != 0).Select(pair => pair.Key).ToArray();
                if (usedBy.Length == 0) continue;

                rows.Add(new LoadedData("Game text", language, StateLocked(language), usedBy));

            }

            return rows;
        }
    }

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
            _failed = [];
            _packageMissing = false;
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

    private PackageDataState StateLocked(BttLanguage language)
    {
        if (_shards.ContainsKey(language)) return PackageDataState.Ready;
        if ((_languageMask & LanguageBit(language)) == 0) return PackageDataState.NotLoaded;
        if (_packageMissing) return PackageDataState.PackageMissing;
        return _failed.Contains(language) ? PackageDataState.Failed : PackageDataState.Loading;
    }

    private void PrepareLocked()
    {
        var version = ++_version;
        Interlocked.Increment(ref _generation);
        var languages = BttLanguageExtensions.AllLanguages.Where(language => (_languageMask & LanguageBit(language)) != 0).ToArray();
        _shards = _shards.Where(pair => languages.Contains(pair.Key)).ToDictionary();
        _failed = [];
        _packageMissing = false;
        if (languages.All(_shards.ContainsKey)) return;

        var existing = new Dictionary<BttLanguage, GameTextShard>(_shards);
        _ = Task.Run(() => Prepare(version, languages, existing));
    }

    private void Prepare(int version, BttLanguage[] languages, Dictionary<BttLanguage, GameTextShard> shards)
    {
        var failed = new HashSet<BttLanguage>();
        var packageMissing = !File.Exists(PackagePaths.InstalledInfo);
        if (!packageMissing)
        {
            foreach (var language in languages)
            {
                lock (_lock)
                {
                    if (_disposed || version != _version) return;
                }

                if (shards.ContainsKey(language)) continue;
                try
                {
                    var data = PackageFiles.Read(PackagePaths.TextsFile(language));
                    shards.Add(language, data == null ? GameTextShard.Empty : GameTextShard.Load(data));
                }
                catch (Exception ex)
                {
                    failed.Add(language);
                    Service.Log.Warning(ex, $"[GameText] Failed to load {language.ToPackageCode()} game text");
                }
            }
        }

        lock (_lock)
        {
            if (_disposed || version != _version) return;
            _shards = packageMissing ? [] : shards;
            _failed = failed;
            _packageMissing = packageMissing;
            Interlocked.Increment(ref _generation);
        }
    }

    private static int LanguageBit(BttLanguage language) => BttLanguageExtensions.AllLanguages.Contains(language) ? 1 << (int)language : 0;
}
