using System.Buffers.Binary;
using BilingualTooltips.Modules.Dialogue.Data;
using Lumina.Text.ReadOnly;

namespace BilingualTooltips.Modules.Items;

internal readonly record struct ItemText(string? Name, string? Description);

internal sealed class ItemTextShard
{
    private readonly Dictionary<uint, ItemText> _items;

    private ItemTextShard(Dictionary<uint, ItemText> items) => _items = items;

    public bool TryGet(uint id, out ItemText text) => _items.TryGetValue(id, out text);

    public static ItemTextShard Load(byte[] data)
    {
        DialogueBinaryPrimitives.ValidateShardHeader(data, "BTT-ITEM-TEXT", 40);
        var count = DialogueBinaryPrimitives.ReadU32(data, 24);
        var dataOffset = DialogueBinaryPrimitives.CheckedOffset(data, DialogueBinaryPrimitives.ReadU64(data, 32));
        if (DialogueBinaryPrimitives.ReadU32(data, 20) != 0
            || DialogueBinaryPrimitives.ReadU32(data, 28) != 40
            || dataOffset != checked(40 + count * 40))
            throw new InvalidOperationException("Invalid item text shard layout.");

        var items = new Dictionary<uint, ItemText>(count);
        uint previousId = 0;
        var nextOffset = 0;
        for (var index = 0; index < count; index++)
        {
            var offset = 40 + index * 40;
            var id = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset, 4));
            var flags = DialogueBinaryPrimitives.ReadU32(data, offset + 4);
            if ((index > 0 && id <= previousId) || id is >= 500_000 and < 2_000_000 || flags is < 1 or > 3)
                throw new InvalidOperationException("Invalid item text row identity or flags.");
            previousId = id;
            var name = ReadField(data, offset + 8, dataOffset, (flags & 1) != 0, ref nextOffset);
            var description = ReadField(data, offset + 24, dataOffset, (flags & 2) != 0, ref nextOffset);
            items.Add(id, new ItemText(name, description));
        }

        if (dataOffset + nextOffset != data.Length)
            throw new InvalidOperationException("Item text shard has trailing bytes.");
        return new ItemTextShard(items);
    }

    private static string? ReadField(byte[] data, int offset, int dataOffset, bool present, ref int nextOffset)
    {
        var start = DialogueBinaryPrimitives.CheckedOffset(data, DialogueBinaryPrimitives.ReadU64(data, offset));
        var length = DialogueBinaryPrimitives.CheckedOffset(data, DialogueBinaryPrimitives.ReadU64(data, offset + 8));
        if (start != nextOffset || (!present && length != 0))
            throw new InvalidOperationException("Invalid item text field offset or presence.");
        DialogueBinaryPrimitives.ValidateRange(data, checked(dataOffset + start), length, "item text");
        nextOffset = checked(start + length);
        return present ? new ReadOnlySeString(data.AsMemory(dataOffset + start, length)).ExtractText() : null;
    }
}
