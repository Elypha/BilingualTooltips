using System.IO;
using BilingualTooltips.Modules.Dialogue.Data;
using BilingualTooltips.Modules.Dialogue.Package;

namespace BilingualTooltips.Modules.GameText;

internal sealed class LanguageShardProvider<TShard> : IDisposable where TShard : class
{
    private readonly BilingualTooltipsPlugin _plugin;
    private readonly Lock _lock = new();
    private readonly Dictionary<string, int> _requirements = new(StringComparer.Ordinal);
    private Dictionary<BttLanguage, TShard> _shards = [];
    private int _languageMask;
    private int _version;
    private int _generation;
    private GameTextLoadState _state;
    private bool _disposed;
    private volatile string _status = "Not loaded";

    private readonly string _role;
    private readonly Func<byte[], TShard> _load;

    public LanguageShardProvider(BilingualTooltipsPlugin plugin, string role, Func<byte[], TShard> load)
    {
        _plugin = plugin;
        _role = role;
        _load = load;
    }

    public string Status => _status;
    public int Generation => Volatile.Read(ref _generation);

    public GameTextLoadState GetState(BttLanguage language)
    {
        lock (_lock)
        {
            return _shards.ContainsKey(language) ? GameTextLoadState.Ready : _state;
        }
    }

    public void SetRequirement(string consumer, IEnumerable<BttLanguage> languages)
    {
        var mask = languages.Aggregate(0, (current, language) => current | LanguageBit(language));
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

    public TShard? GetShard(BttLanguage language)
    {
        lock (_lock)
        {
            return _shards.GetValueOrDefault(language);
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

    private void PrepareLocked()
    {
        var version = ++_version;
        Interlocked.Increment(ref _generation);
        var languages = BttLanguageExtensions.PackageLanguages.Where(language => (_languageMask & LanguageBit(language)) != 0).ToArray();
        _shards = _shards.Where(pair => languages.Contains(pair.Key)).ToDictionary();
        if (languages.Length == 0)
        {
            _state = GameTextLoadState.NotLoaded;
            _status = "Not loaded";
            return;
        }

        if (languages.All(_shards.ContainsKey))
        {
            _state = GameTextLoadState.Ready;
            _status = LoadedStatus(languages);
            return;
        }

        var existing = new Dictionary<BttLanguage, TShard>(_shards);
        var customPath = _plugin.Config.TalkDialogueDataPath;
        _state = GameTextLoadState.Loading;
        _status = $"Loading {_role} data";
        _ = Task.Run(() => Prepare(version, languages, existing, customPath));
    }

    private void Prepare(int version, BttLanguage[] languages, Dictionary<BttLanguage, TShard> shards, string? customPath)
    {
        try
        {
            if (!DialogueStore.TryResolveDataPath(customPath, out var manifestPath, out _))
            {
                Complete(version, [], GameTextLoadState.PackageMissing, "No resource package installed");
                return;
            }

            DialoguePackageJson.ReadPackageManifestFile(manifestPath);
            var directory = Path.GetDirectoryName(manifestPath)!;
            DialoguePackageLayout.ValidateExactFileSet(directory, DialoguePackageStorage.InstalledZstd);
            foreach (var language in languages)
            {
                lock (_lock)
                {
                    if (_disposed || version != _version) return;
                }

                if (shards.ContainsKey(language)) continue;
                var path = DialoguePackageLayout.RequiredShardPath(DialoguePackageStorage.InstalledZstd, _role, language.ToPackageCode());
                shards.Add(language, _load(DialogueShardReader.ReadInstalledPackageFile(directory, path)));
            }

            Complete(version, shards, GameTextLoadState.Ready, LoadedStatus(languages));
        }
        catch (Exception ex)
        {
            Complete(version, [], GameTextLoadState.Failed, $"Failed to load {_role} data");
            Service.Log.Warning(ex, $"[GameText] Failed to load {_role} text shards");
        }
    }

    private void Complete(int version, Dictionary<BttLanguage, TShard> shards, GameTextLoadState state, string status)
    {
        lock (_lock)
        {
            if (_disposed || version != _version) return;
            _shards = shards;
            _state = state;
            _status = status;
            Interlocked.Increment(ref _generation);
        }
    }

    private static int LanguageBit(BttLanguage language) => BttLanguageExtensions.PackageLanguages.Contains(language) ? 1 << (int)language : 0;

    private string LoadedStatus(IEnumerable<BttLanguage> languages) => $"Loaded {_role} data: {string.Join(", ", languages.Select(language => language.DisplayName()))}";
}
