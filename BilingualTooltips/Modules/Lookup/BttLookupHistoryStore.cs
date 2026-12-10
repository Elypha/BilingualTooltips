using System.IO;
using System.Text.Json;

namespace BilingualTooltips.Modules.Lookup;

public sealed class BttLookupHistoryStore
{
    private const string FileName = "lookup-history.json";
    private static readonly TimeSpan SaveDebounce = TimeSpan.FromSeconds(2);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private readonly Lock _lock = new();
    private readonly string _path;
    private readonly List<BttLookupHistoryEntry> _entries = [];
    private BttLookupHistoryEntry[]? _snapshot;
    private bool _dirty;
    private DateTimeOffset _saveDueAt;
    private Task _pendingWrite = Task.CompletedTask;
    private volatile bool _writeFailed;

    public BttLookupHistoryStore()
    {
        _path = Path.Combine(Service.PluginInterface.GetPluginConfigDirectory(), FileName);
        Load();
    }

    private void Load()
    {
        if (!File.Exists(_path)) return;

        try
        {
            var loaded = JsonSerializer.Deserialize<List<BttLookupHistoryEntry>>(File.ReadAllText(_path), JsonOptions);
            if (loaded == null) return;

            _entries.AddRange(loaded
                .Where(static entry => entry.Key.IsValid && !string.IsNullOrWhiteSpace(entry.DisplayName))
                .OrderByDescending(static entry => entry.LastSeenAt));
        }
        catch (Exception ex)
        {
            Service.Log.Warning(ex, "[LookupHistory] Failed to load lookup history");
        }
    }

    // newest first
    public IReadOnlyList<BttLookupHistoryEntry> Entries
    {
        get
        {
            lock (_lock)
            {
                return _snapshot ??= _entries.ToArray();
            }
        }
    }

    public void Record(BttLookupKey key, string displayName, int limit)
    {
        if (!key.IsValid) return;

        displayName = BttLookupDisplay.FirstLine(displayName);
        if (string.IsNullOrWhiteSpace(displayName)) return;

        lock (_lock)
        {
            var now = DateTimeOffset.UtcNow;
            var index = _entries.FindIndex(entry => entry.Key == key);
            var count = 1;
            if (index >= 0)
            {
                count += _entries[index].Count;
                _entries.RemoveAt(index);
            }

            _entries.Insert(0, new BttLookupHistoryEntry
            {
                Key = key,
                DisplayName = displayName,
                LastSeenAt = now,
                Count = count,
            });
            PruneLocked(limit);
            ChangedLocked();
            _saveDueAt = now + SaveDebounce;
        }
    }

    public void Prune(int limit)
    {
        lock (_lock)
        {
            if (!PruneLocked(limit)) return;

            ChangedLocked();
            SaveLocked();
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _entries.Clear();
            ChangedLocked();
            SaveLocked();
        }
    }

    public void FlushIfDue()
    {
        lock (_lock)
        {
            if (_dirty && DateTimeOffset.UtcNow >= _saveDueAt) SaveLocked();
        }
    }

    public void Flush()
    {
        Task pendingWrite;
        lock (_lock)
        {
            if (_dirty) SaveLocked();
            pendingWrite = _pendingWrite;
        }

        pendingWrite.Wait();
    }

    private bool PruneLocked(int limit)
    {
        if (_entries.Count <= limit) return false;

        _entries.RemoveRange(limit, _entries.Count - limit);
        return true;
    }

    private void ChangedLocked()
    {
        _snapshot = null;
        _dirty = true;
    }

    // written off the game thread one at a time, so the last write has the latest entries
    private void SaveLocked()
    {
        var json = JsonSerializer.Serialize(_entries, JsonOptions);
        _dirty = false;
        _pendingWrite = _pendingWrite.ContinueWith(_ => Write(json), TaskScheduler.Default);
    }

    private void Write(string json)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var tempPath = $"{_path}.new";
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, _path, true);
            _writeFailed = false;
        }
        catch (Exception ex)
        {
            if (!_writeFailed) Service.Log.Warning(ex, "[LookupHistory] Failed to save lookup history, will retry");
            _writeFailed = true;
            lock (_lock)
            {
                _dirty = true;
                _saveDueAt = DateTimeOffset.UtcNow + SaveDebounce;
            }
        }
    }
}
