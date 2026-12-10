using BilingualTooltips.Modules.Package;

namespace BilingualTooltips.Modules.Dialogue.Data;

internal sealed class DialogueCommonShard
{
    private readonly Lock _entryIdIndexLock = new();
    private Dictionary<string, int>? _entryIdsByKey;

    public int EntryCount => Keys.Length;
    public string[] Keys { get; }

    private DialogueCommonShard(string[] keys)
    {
        Keys = keys;
    }

    public static DialogueCommonShard Load(byte[] data)
    {
        var reader = new PackageReader(data);
        var keys = reader.Utf8s(reader.Counts(reader.Count()));
        reader.End();
        return new DialogueCommonShard(keys);
    }

    public bool TryGetEntryId(string key, out int entryId)
    {
        var index = _entryIdsByKey;
        if (index == null)
        {
            lock (_entryIdIndexLock)
            {
                index = _entryIdsByKey ??= BuildEntryIdIndex(Keys);
            }
        }

        return index.TryGetValue(key, out entryId);
    }

    private static Dictionary<string, int> BuildEntryIdIndex(string[] keys)
    {
        var index = new Dictionary<string, int>(keys.Length, StringComparer.Ordinal);
        for (var entryId = 0; entryId < keys.Length; entryId++)
        {
            index[keys[entryId]] = entryId;
        }

        return index;
    }
}
