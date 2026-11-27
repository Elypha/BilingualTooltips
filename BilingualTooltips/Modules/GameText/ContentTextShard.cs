using System.Buffers.Binary;
using BilingualTooltips.Modules.Dialogue.Data;
using Lumina.Text.ReadOnly;

namespace BilingualTooltips.Modules.GameText;

internal sealed class ContentTextShard
{
    private readonly Dictionary<GameTextResolver.ContentReference, string> _names;

    private ContentTextShard(Dictionary<GameTextResolver.ContentReference, string> names) => _names = names;

    public bool TryGet(GameTextResolver.ContentReference reference, out string text) => _names.TryGetValue(reference, out text!);

    public static ContentTextShard Load(byte[] data)
    {
        DialogueBinaryPrimitives.ValidateShardHeader(data, "BTT-CONTENT-TEXT", 40);
        var count = DialogueBinaryPrimitives.ReadU32(data, 24);
        var dataOffset = DialogueBinaryPrimitives.CheckedOffset(data, DialogueBinaryPrimitives.ReadU64(data, 32));
        if (DialogueBinaryPrimitives.ReadU32(data, 20) != 0
            || DialogueBinaryPrimitives.ReadU32(data, 28) != 24
            || dataOffset != checked(40 + count * 24))
            throw new InvalidOperationException("Invalid content name shard layout.");

        var names = new Dictionary<GameTextResolver.ContentReference, string>(count);
        var previousKind = GameTextResolver.ContentType.Unknown;
        uint previousId = 0;
        var nextOffset = 0;
        for (var index = 0; index < count; index++)
        {
            var offset = 40 + index * 24;
            var kind = (GameTextResolver.ContentType)DialogueBinaryPrimitives.ReadU32(data, offset);
            var id = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset + 4, 4));
            var start = DialogueBinaryPrimitives.CheckedOffset(data, DialogueBinaryPrimitives.ReadU64(data, offset + 8));
            var length = DialogueBinaryPrimitives.CheckedOffset(data, DialogueBinaryPrimitives.ReadU64(data, offset + 16));
            if (kind is < GameTextResolver.ContentType.Duty or > GameTextResolver.ContentType.CosmicMission
                || kind < previousKind
                || (kind == previousKind && id <= previousId))
                throw new InvalidOperationException("Invalid content name row identity.");
            if (start != nextOffset)
                throw new InvalidOperationException("Invalid content name offset.");

            DialogueBinaryPrimitives.ValidateRange(data, checked(dataOffset + start), length, "content name");
            nextOffset = checked(start + length);
            previousKind = kind;
            previousId = id;
            var name = new ReadOnlySeString(data.AsMemory(dataOffset + start, length)).ExtractText();
            names.Add(new GameTextResolver.ContentReference(kind, id), name);
        }

        if (dataOffset + nextOffset != data.Length)
            throw new InvalidOperationException("Content name shard has trailing bytes.");
        return new ContentTextShard(names);
    }
}
