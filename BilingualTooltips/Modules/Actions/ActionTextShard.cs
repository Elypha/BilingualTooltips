using System.Buffers.Binary;
using BilingualTooltips.Modules.Dialogue.Data;
using Lumina.Text.ReadOnly;

namespace BilingualTooltips.Modules.Actions;

internal enum ActionTextKind : uint
{
    Action = 1,
    GeneralAction,
    Trait,
    MainCommand,
    Companion,
    Mount,
    DeepDungeonItem,
    DeepDungeonEquipment,
    DeepDungeonMagicStone,
    DeepDungeonDemiclone,
    DeepDungeon4GimmickEffect,
    MycTemporaryItem,
    MkdTrait,
}

internal readonly record struct ActionText(string? Name, string? Description, uint MappedAction);

internal sealed class ActionTextShard
{
    private readonly Dictionary<(ActionTextKind Kind, uint Id), ActionText> _rows;

    private ActionTextShard(Dictionary<(ActionTextKind, uint), ActionText> rows) => _rows = rows;

    public bool TryGet(ActionTextKind kind, uint id, out ActionText text) => _rows.TryGetValue((kind, id), out text);

    public static ActionTextShard Load(byte[] data)
    {
        DialogueBinaryPrimitives.ValidateShardHeader(data, "BTT-ACTION-TEXT", 40);
        var count = DialogueBinaryPrimitives.ReadU32(data, 24);
        var dataOffset = DialogueBinaryPrimitives.CheckedOffset(data, DialogueBinaryPrimitives.ReadU64(data, 32));
        if (DialogueBinaryPrimitives.ReadU32(data, 20) != 0
            || DialogueBinaryPrimitives.ReadU32(data, 28) != 48
            || dataOffset != checked(40 + count * 48))
            throw new InvalidOperationException("Invalid action text shard layout.");

        var rows = new Dictionary<(ActionTextKind, uint), ActionText>(count);
        ActionTextKind previousKind = 0;
        uint previousId = 0;
        var nextOffset = 0;
        for (var index = 0; index < count; index++)
        {
            var offset = 40 + index * 48;
            var kind = (ActionTextKind)DialogueBinaryPrimitives.ReadU32(data, offset);
            var id = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset + 4, 4));
            var flags = DialogueBinaryPrimitives.ReadU32(data, offset + 8);
            var mappedAction = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset + 12, 4));
            if (kind is < ActionTextKind.Action or > ActionTextKind.MkdTrait
                || kind < previousKind
                || (kind == previousKind && id <= previousId))
                throw new InvalidOperationException("Invalid action text row identity.");

            // myc rows have no text, only the action they map to
            var validFlags = kind == ActionTextKind.MycTemporaryItem
                ? flags == 4
                : flags is >= 1 and <= 3 && mappedAction == 0;
            if (!validFlags)
                throw new InvalidOperationException("Invalid action text row flags.");

            previousKind = kind;
            previousId = id;
            var name = ReadField(data, offset + 16, dataOffset, (flags & 1) != 0, ref nextOffset);
            var description = ReadField(data, offset + 32, dataOffset, (flags & 2) != 0, ref nextOffset);
            rows.Add((kind, id), new ActionText(name, description, mappedAction));
        }

        if (dataOffset + nextOffset != data.Length)
            throw new InvalidOperationException("Action text shard has trailing bytes.");
        return new ActionTextShard(rows);
    }

    private static string? ReadField(byte[] data, int offset, int dataOffset, bool present, ref int nextOffset)
    {
        var start = DialogueBinaryPrimitives.CheckedOffset(data, DialogueBinaryPrimitives.ReadU64(data, offset));
        var length = DialogueBinaryPrimitives.CheckedOffset(data, DialogueBinaryPrimitives.ReadU64(data, offset + 8));
        if (start != nextOffset || (!present && length != 0))
            throw new InvalidOperationException("Invalid action text field offset or presence.");
        DialogueBinaryPrimitives.ValidateRange(data, checked(dataOffset + start), length, "action text");
        nextOffset = checked(start + length);
        return present ? new ReadOnlySeString(data.AsMemory(dataOffset + start, length)).ExtractText() : null;
    }
}
