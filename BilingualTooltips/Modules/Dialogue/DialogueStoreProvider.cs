using System.IO;
using BilingualTooltips.Modules.Dialogue.Data;
using BilingualTooltips.Modules.Package;

namespace BilingualTooltips.Modules.Dialogue;

public sealed class DialogueStoreProvider : IDisposable
{
    public const string TalkRuntimeConsumer = "talk-runtime";

    private readonly BilingualTooltipsPlugin _plugin;
    private readonly Lock _lock = new();
    private readonly Dictionary<string, DialogueShardRequirement> _requirements = new(StringComparer.Ordinal);

    private DialogueStore? _store;
    private DateTime _storeInstalledAt;
    private int _version;
    private int _preparedVersion = -1;
    private int _generation;
    private Task? _prepareTask;
    private CancellationTokenSource? _prepareCancellationTokenSource;
    private volatile string _status = "Not loaded";
    private volatile bool _disposed;

    public DialogueStoreProvider(BilingualTooltipsPlugin plugin)
    {
        _plugin = plugin;
    }

    public int Generation => Volatile.Read(ref _generation);

    public bool IsPreparing
    {
        get
        {
            lock (_lock)
            {
                return _prepareTask is { IsCompleted: false };
            }
        }
    }

    public void SetRequirement(string consumer, DialogueShardRequirement requirement)
    {
        lock (_lock)
        {
            if (requirement.RequiresStore)
            {
                if (_requirements.TryGetValue(consumer, out var currentRequirement) && currentRequirement.Equals(requirement))
                    return;

                _requirements[consumer] = requirement;
            }
            else
            {
                if (!_requirements.Remove(consumer)) return;
            }

            OnRequirementsChangedLocked();
        }

        StartPrepareIfNeeded();
    }

    public void ClearRequirement(string consumer)
    {
        lock (_lock)
        {
            if (!_requirements.Remove(consumer)) return;

            _version++;
            _prepareCancellationTokenSource?.Cancel();
            if (_requirements.Count == 0)
            {
                DropStoreLocked("Not loaded");
                _preparedVersion = _version;
            }
        }

        StartPrepareIfNeeded();
    }

    public void Invalidate()
    {
        lock (_lock)
        {
            _version++;
            _preparedVersion = _requirements.Count == 0 ? _version : -1;
            _prepareCancellationTokenSource?.Cancel();
            DropStoreLocked("Not loaded");
        }

        StartPrepareIfNeeded();
    }

    public IReadOnlyList<LoadedData> Loaded()
    {
        lock (_lock)
        {
            if (_requirements.Count == 0) return [];

            var rows = new List<LoadedData> { new("Dialogue entries", null, _store != null ? "Loaded" : _status, _requirements.Keys.ToArray()) };
            foreach (var language in BttLanguageExtensions.AllLanguages)
            {
                AddShard("Dialogue matching", language, _store?.HasMatchShard(language) == true, static requirement => requirement.MatchShards);
            }

            foreach (var language in BttLanguageExtensions.AllLanguages)
            {
                AddShard("Dialogue text", language, _store?.HasTemplateShard(language) == true, static requirement => requirement.TemplateShards);
            }

            return rows;

            void AddShard(string data, BttLanguage language, bool loaded, Func<DialogueShardRequirement, IReadOnlySet<BttLanguage>> shards)
            {
                var usedBy = _requirements.Where(pair => shards(pair.Value).Contains(language)).Select(pair => pair.Key).ToArray();
                if (usedBy.Length > 0) rows.Add(new LoadedData(data, language, loaded ? "Loaded" : _status, usedBy));
            }
        }
    }

    public bool TryGetStore(DialogueShardRequirement requirement, out DialogueStore store)
    {
        lock (_lock)
        {
            if (_store != null && requirement.IsSatisfiedBy(_store))
            {
                store = _store;
                return true;
            }
        }

        StartPrepareIfNeeded();
        store = null!;
        return false;
    }

    public void Dispose()
    {
        _disposed = true;
        lock (_lock)
        {
            _prepareCancellationTokenSource?.Cancel();
            _requirements.Clear();
            DropStoreLocked("Not loaded");
        }
    }

    private void StartPrepareIfNeeded()
    {
        if (_disposed) return;

        lock (_lock)
        {
            if (_prepareTask is { IsCompleted: false }) return;
            if (_preparedVersion == _version) return;

            _prepareCancellationTokenSource?.Dispose();
            _prepareCancellationTokenSource = new CancellationTokenSource();
            var cancellationTokenSource = _prepareCancellationTokenSource;
            _prepareTask = Task.Run(() => PrepareLoop(cancellationTokenSource.Token), cancellationTokenSource.Token);
            _prepareTask.ContinueWith(
                _ => StartPrepareIfNeeded(),
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }
    }

    private void PrepareLoop(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested && !_disposed)
            {
                DialogueShardRequirement requirement;
                DialogueStore? currentStore;
                DateTime currentInstalledAt;
                int version;

                lock (_lock)
                {
                    version = _version;
                    requirement = DialogueShardRequirement.Merge(_requirements.Values);
                    if (!requirement.RequiresStore)
                    {
                        DropStoreLocked("Not loaded");
                        _preparedVersion = version;
                        return;
                    }

                    currentStore = _store;
                    currentInstalledAt = _storeInstalledAt;
                    _status = currentStore == null ? "Loading data" : "Preparing data";
                }

                var installed = File.Exists(PackagePaths.InstalledInfo);
                var installedAt = installed ? File.GetLastWriteTimeUtc(PackagePaths.InstalledInfo) : default;
                var store = !installed ? null
                    : currentStore != null && currentInstalledAt == installedAt ? currentStore
                    : DialogueStore.Load();
                if (store == null)
                {
                    lock (_lock)
                    {
                        if (version != _version) continue;

                        DropStoreLocked(installed ? "No dialogue in the resource package" : "No resource package installed");
                        _preparedVersion = version;
                    }

                    return;
                }

                cancellationToken.ThrowIfCancellationRequested();
                store.PrepareShards(requirement, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();

                lock (_lock)
                {
                    if (version != _version) continue;

                    store.TrimTo(requirement);
                    _store = store;
                    _storeInstalledAt = installedAt;
                    _status = $"Loaded {store.EntryCount:N0} entries";
                    _preparedVersion = version;
                    AdvanceGenerationLocked();
                    return;
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Expected when requirements change or the plugin is disposed.
        }
        catch (Exception ex)
        {
            lock (_lock)
            {
                DropStoreLocked("Failed to load dialogue data");
                _preparedVersion = _version;
            }

            Service.Log.Warning(ex, "[DialogueStoreProvider] Failed to prepare dialogue store");
        }
    }

    private void OnRequirementsChangedLocked()
    {
        _version++;
        _prepareCancellationTokenSource?.Cancel();
        if (_requirements.Count == 0)
        {
            DropStoreLocked("Not loaded");
            _preparedVersion = _version;
        }
    }

    private void DropStoreLocked(string status)
    {
        _store = null;
        _storeInstalledAt = default;
        _status = status;
        AdvanceGenerationLocked();
    }

    private void AdvanceGenerationLocked()
    {
        Interlocked.Increment(ref _generation);
    }
}
