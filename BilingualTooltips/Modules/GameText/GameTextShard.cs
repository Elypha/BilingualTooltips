using BilingualTooltips.Modules.Package;
using Lumina.Text.ReadOnly;

namespace BilingualTooltips.Modules.GameText;

internal sealed class GameTextShard
{
    private readonly Dictionary<(string Sheet, string Field), int> _columns;
    private readonly Dictionary<(int Column, uint RowId), string> _texts;

    private GameTextShard(Dictionary<(string, string), int> columns, Dictionary<(int, uint), string> texts)
    {
        _columns = columns;
        _texts = texts;
    }

    public static GameTextShard Empty { get; } = new([], []);

    public bool HasColumn(string sheet, string field) => _columns.ContainsKey((sheet, field));

    public bool TryGet(string sheet, string field, uint rowId, out string text)
    {
        text = "";
        return _columns.TryGetValue((sheet, field), out var column) && _texts.TryGetValue((column, rowId), out text!);
    }

    public IEnumerable<(string Sheet, uint RowId, string Text)> Texts(string field)
    {
        var sheets = _columns
            .Where(pair => pair.Key.Field == field)
            .ToDictionary(static pair => pair.Value, static pair => pair.Key.Sheet);
        foreach (var ((column, rowId), text) in _texts)
        {
            if (sheets.TryGetValue(column, out var sheet)) yield return (sheet, rowId, text);
        }
    }

    // skip columns we don't know, newer packages can add more
    public static GameTextShard Load(byte[] data)
    {
        var reader = new PackageReader(data);
        var columnCount = reader.Count();
        var rowCount = reader.Count();
        var nameLengths = reader.Counts(columnCount * 2);
        // none of the known sheets has subrows, subrow id is ignored
        var rows = new (int Column, uint RowId, int Length)[rowCount];
        for (var index = 0; index < rowCount; index++)
        {
            var column = reader.Count();
            var rowId = reader.U32();
            reader.U32();
            rows[index] = (column, rowId, reader.Count());
        }

        var known = new bool[columnCount];
        var columns = new Dictionary<(string, string), int>();
        for (var column = 0; column < columnCount; column++)
        {
            var sheet = reader.Utf8(nameLengths[column * 2]);
            var field = reader.Utf8(nameLengths[column * 2 + 1]);
            known[column] = GameTextColumns.TryGet(sheet, field, out _);
            columns.Add((sheet, field), column);
        }

        var texts = new Dictionary<(int, uint), string>();
        foreach (var (column, rowId, length) in rows)
        {
            var start = reader.Skip(length);
            if (!known[column]) continue;

            texts.Add((column, rowId), new ReadOnlySeString(data.AsMemory(start, length)).ExtractText());
        }

        reader.End();
        return new GameTextShard(columns, texts);
    }
}
