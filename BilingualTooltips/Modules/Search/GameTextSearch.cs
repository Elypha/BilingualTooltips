using BilingualTooltips.Modules.GameText;
using BilingualTooltips.Modules.Package;

namespace BilingualTooltips.Modules.Search;

internal sealed record GameTextSearchRow(string Source, string Target);

internal sealed record GameTextSearchResult(BttLanguage Source, BttLanguage Target, GameTextSearchRow[] Rows, bool Truncated);

internal sealed class GameTextSearch
{
    public const string Consumer = "search";
    private const int RowLimit = 500;

    private readonly GameTextStoreProvider _store;
    private readonly Lock _lock = new();
    private readonly Dictionary<BttLanguage, NameIndex> _indexes = [];
    private readonly HashSet<BttLanguage> _building = [];
    private readonly HashSet<BttLanguage> _failed = [];
    private BttLanguage[] _languages = [];
    private SearchRequest? _lastRequest;
    private int _version;
    private GameTextSearchResult? _result;

    public GameTextSearch(GameTextStoreProvider store)
    {
        _store = store;
    }

    public GameTextSearchResult? Result => Volatile.Read(ref _result);

    public void Use(BttLanguage source, BttLanguage target)
    {
        BttLanguage[] languages = source == target ? [source] : [source, target];
        _store.SetRequirement(Consumer, languages);
        lock (_lock)
        {
            if (_languages.SequenceEqual(languages)) return;

            _languages = languages;
            foreach (var language in _indexes.Keys.Except(languages).ToArray())
            {
                _indexes.Remove(language);
            }

            _failed.IntersectWith(languages);
        }
    }

    public void Clear()
    {
        _store.ClearRequirement(Consumer);
        lock (_lock)
        {
            _languages = [];
            _indexes.Clear();
            _failed.Clear();
            _lastRequest = null;
            _version++;
            Volatile.Write(ref _result, null);
        }
    }

    public PackageDataState Prepare(BttLanguage language)
    {
        GameTextShard? shard = null;
        if (!ClientGameTextReader.HasLanguage(language))
        {
            var (state, loaded) = _store.Snapshot(language);
            if (state != PackageDataState.Ready || loaded == null) return state;

            shard = loaded;
        }

        lock (_lock)
        {
            if (_failed.Contains(language)) return PackageDataState.Failed;
            if (_indexes.TryGetValue(language, out var index) && index.Source == shard) return PackageDataState.Ready;
            if (!_building.Add(language)) return PackageDataState.Loading;
        }

        _ = Task.Run(() => Build(language, shard));
        return PackageDataState.Loading;
    }

    public void Search(string query, BttLanguage source, BttLanguage target)
    {
        SearchRequest request;
        int version;
        lock (_lock)
        {
            if (!_indexes.TryGetValue(source, out var sourceIndex) || !_indexes.TryGetValue(target, out var targetIndex)) return;

            request = new SearchRequest(query, source, target, sourceIndex, targetIndex);
            if (request == _lastRequest) return;

            _lastRequest = request;
            version = ++_version;
        }

        _ = Task.Run(() =>
        {
            var result = request.Run();
            lock (_lock)
            {
                if (version == _version) Volatile.Write(ref _result, result);
            }
        });
    }

    private void Build(BttLanguage language, GameTextShard? shard)
    {
        NameIndex? index = null;
        try
        {
            index = NameIndex.Build(language, shard);
        }
        catch (Exception ex)
        {
            Service.Log.Error(ex, $"[Search] Failed to read {language} names");
        }

        lock (_lock)
        {
            _building.Remove(language);
            if (!_languages.Contains(language)) return;

            if (index == null) _failed.Add(language);
            else _indexes[language] = index;
        }
    }

    private sealed record SearchRequest(string Query, BttLanguage Source, BttLanguage Target, NameIndex SourceIndex, NameIndex TargetIndex)
    {
        public GameTextSearchResult Run()
        {
            var key = NameIndex.Normalise(Query);
            if (key.Length == 0) return new GameTextSearchResult(Source, Target, [], false);

            var matches = new List<(int Rank, NameIndex.Entry Entry)>();
            foreach (var entry in SourceIndex.Entries)
            {
                var at = entry.Key.IndexOf(key, StringComparison.Ordinal);
                if (at < 0) continue;

                matches.Add((entry.Key.Length == key.Length ? 0 : at == 0 ? 1 : 2, entry));
            }

            matches.Sort(static (a, b) =>
                a.Rank != b.Rank ? a.Rank.CompareTo(b.Rank)
                : a.Entry.Text.Length != b.Entry.Text.Length ? a.Entry.Text.Length.CompareTo(b.Entry.Text.Length)
                : string.CompareOrdinal(a.Entry.Text, b.Entry.Text));

            var pairs = matches.Select(match => new GameTextSearchRow(match.Entry.Text, TargetIndex.Text(match.Entry.Sheet, match.Entry.RowId))).ToArray();
            var translated = pairs.Where(static pair => pair.Target.Length > 0).Select(static pair => pair.Source).ToHashSet();

            // enemy actions repeat the same names many times, and some rows have no text in the target language
            var seen = new HashSet<GameTextSearchRow>();
            var rows = new List<GameTextSearchRow>();
            foreach (var pair in pairs)
            {
                if (pair.Target.Length == 0 && translated.Contains(pair.Source)) continue;
                if (!seen.Add(pair)) continue;
                if (rows.Count == RowLimit) return new GameTextSearchResult(Source, Target, [.. rows], true);

                rows.Add(pair);
            }

            return new GameTextSearchResult(Source, Target, [.. rows], false);
        }
    }

    private sealed class NameIndex
    {
        private readonly Dictionary<(string Sheet, uint RowId), string> _texts;

        private NameIndex(GameTextShard? source, Dictionary<(string Sheet, uint RowId), string> texts)
        {
            Source = source;
            _texts = texts;
            Entries = [.. texts.Select(static pair => new Entry(pair.Key.Sheet, pair.Key.RowId, pair.Value, Normalise(pair.Value)))];
        }

        public GameTextShard? Source { get; }
        public Entry[] Entries { get; }

        public string Text(string sheet, uint rowId) => _texts.GetValueOrDefault((sheet, rowId), "");

        public static NameIndex Build(BttLanguage language, GameTextShard? shard)
        {
            var texts = new Dictionary<(string Sheet, uint RowId), string>();
            if (shard == null)
            {
                foreach (var column in GameTextColumns.WithField(GameTextColumns.Name))
                {
                    foreach (var rowId in ClientGameTextReader.RowIds(column.Sheet))
                    {
                        if (column.ReadClient(rowId, language) is { Length: > 0 } text) texts[(column.Sheet, rowId)] = text;
                    }
                }
            }
            else
            {
                foreach (var (sheet, rowId, text) in shard.Texts(GameTextColumns.Name))
                {
                    if (text.Length > 0) texts[(sheet, rowId)] = text;
                }
            }

            return new NameIndex(shard, texts);
        }

        // kana dakuten aren't in the combining diacritics block, so が and か stay apart
        public static string Normalise(string text)
        {
            var decomposed = text.Normalize(NormalizationForm.FormKC).ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var builder = new StringBuilder(decomposed.Length);
            foreach (var c in decomposed)
            {
                if (c is >= '̀' and <= 'ͯ' or '­') continue;

                builder.Append(c is >= 'ァ' and <= 'ヶ' ? (char)(c - 0x60) : c);
            }

            return builder.ToString().Normalize(NormalizationForm.FormC);
        }

        public readonly record struct Entry(string Sheet, uint RowId, string Text, string Key);
    }
}
