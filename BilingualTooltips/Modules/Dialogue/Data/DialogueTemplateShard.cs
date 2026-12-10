using BilingualTooltips.Modules.Package;

namespace BilingualTooltips.Modules.Dialogue.Data;

internal sealed class DialogueTemplateShard
{
    private const byte GuessesBranchFlag = 1;

    private readonly byte[] _data;
    private readonly int[] _offsets;
    private readonly int _entryFlagsOffset;
    private readonly int _templateBytesOffset;

    private int EntryCount => _offsets.Length - 1;

    private DialogueTemplateShard(byte[] data, int[] offsets, int entryFlagsOffset, int templateBytesOffset)
    {
        _data = data;
        _offsets = offsets;
        _entryFlagsOffset = entryFlagsOffset;
        _templateBytesOffset = templateBytesOffset;
    }

    public static DialogueTemplateShard Load(byte[] data, int entryCount)
    {
        var reader = new PackageReader(data);
        if (reader.Count() != entryCount)
            throw new InvalidOperationException("Template shard and entries have different entry counts.");

        var offsets = new int[entryCount + 1];
        for (var index = 0; index < entryCount; index++)
        {
            offsets[index + 1] = checked(offsets[index] + reader.Count());
        }

        var entryFlagsOffset = reader.Skip(entryCount);
        var templateBytesOffset = reader.Skip(offsets[^1]);
        reader.End();
        return new DialogueTemplateShard(data, offsets, entryFlagsOffset, templateBytesOffset);
    }

    // a language the package doesn't have
    public static DialogueTemplateShard Empty(int entryCount) => new(new byte[entryCount], new int[entryCount + 1], 0, 0);

    public bool GuessesBranch(int entryId) => (_data[_entryFlagsOffset + entryId] & GuessesBranchFlag) != 0;

    public bool SameTemplate(int left, int right) =>
        TemplateBytes(left).SequenceEqual(TemplateBytes(right));

    private ReadOnlySpan<byte> TemplateBytes(int entryId) =>
        _data.AsSpan(_templateBytesOffset + _offsets[entryId], _offsets[entryId + 1] - _offsets[entryId]);

    public DialogueTemplate GetTemplate(int entryId)
    {
        if ((uint)entryId >= (uint)EntryCount)
            throw new InvalidOperationException("Template shard entry id is out of range.");

        return DialogueTemplate.Read(TemplateBytes(entryId));
    }
}
