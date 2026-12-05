using System.Buffers.Binary;
using static BilingualTooltips.Modules.Dialogue.Data.DialogueBinaryPrimitives;

namespace BilingualTooltips.Modules.Dialogue.Data;

internal sealed class DialogueMatchShard
{
    private const ushort SchemaVersion = 2;
    private const uint HoleFlag = 0x80000000;

    private readonly Dictionary<string, int[]> _exactIndex;
    private readonly DialoguePattern[] _patterns;

    private DialogueMatchShard(Dictionary<string, int[]> exactIndex, DialoguePattern[] patterns)
    {
        _exactIndex = exactIndex;
        _patterns = patterns;
    }

    public static DialogueMatchShard Load(byte[] data, int expectedEntryCount)
    {
        ValidateShardHeader(data, "BTT-PKG-MATCHIDX", 96, SchemaVersion);
        var entryCount = ReadU32(data, 24);
        if (entryCount != expectedEntryCount)
            throw new InvalidOperationException($"Match shard count mismatch. Expected {expectedEntryCount}, got {entryCount}.");

        var exactCount = ReadU32(data, 28);
        var exactCandidateCount = ReadU32(data, 32);
        var patternCount = ReadU32(data, 36);
        var exactRowsOffset = CheckedOffset(data, ReadU64(data, 40));
        var exactCandidatesOffset = CheckedOffset(data, ReadU64(data, 48));
        var patternRowsOffset = CheckedOffset(data, ReadU64(data, 56));
        var patternSegmentsOffset = CheckedOffset(data, ReadU64(data, 64));
        var patternSegmentCount = ReadU32(data, 72);
        var stringCount = ReadU32(data, 76);
        var stringOffsetsOffset = CheckedOffset(data, ReadU64(data, 80));
        var stringBytesOffset = CheckedOffset(data, ReadU64(data, 88));
        ValidateRange(data, exactRowsOffset, checked(exactCount * 12), "match shard exact rows");
        ValidateRange(data, exactCandidatesOffset, checked(exactCandidateCount * 4), "match shard exact candidates");
        ValidateRange(data, patternRowsOffset, checked(patternCount * 16), "match shard pattern rows");
        ValidateRange(data, patternSegmentsOffset, checked(patternSegmentCount * 4), "match shard pattern segments");
        ValidateRange(data, stringOffsetsOffset, checked((stringCount + 1) * 8), "match shard string offsets");
        var strings = ReadStringPool(
            data,
            stringCount,
            stringOffsetsOffset,
            stringBytesOffset,
            data.Length - stringBytesOffset);

        var exactCandidates = ReadExactCandidates(data, exactCandidatesOffset, exactCandidateCount, expectedEntryCount);
        var exactIndex = ReadExactIndex(data, exactRowsOffset, exactCount, exactCandidates, strings);
        var patterns = ReadPatterns(
            data,
            patternRowsOffset,
            patternCount,
            patternSegmentsOffset,
            patternSegmentCount,
            strings,
            expectedEntryCount);

        return new DialogueMatchShard(exactIndex, patterns);
    }

    public bool TryExact(string text, out int[] candidates) =>
        _exactIndex.TryGetValue(text, out candidates!);

    // stored most specific first
    public IEnumerable<DialoguePattern> MatchingPatterns(string text, DialoguePlayerName playerName)
    {
        foreach (var pattern in _patterns)
        {
            if (pattern.LiteralLength > text.Length) continue;
            if (pattern.Matches(text, playerName)) yield return pattern;
        }
    }

    private static int[] ReadExactCandidates(
        byte[] data,
        int exactCandidatesOffset,
        int exactCandidateCount,
        int expectedEntryCount)
    {
        var exactCandidates = new int[exactCandidateCount];
        for (var index = 0; index < exactCandidates.Length; index++)
        {
            var entryId = ReadU32(data, exactCandidatesOffset + index * 4);
            if (entryId >= expectedEntryCount)
                throw new InvalidOperationException("Match shard exact candidate entry id is out of range.");

            exactCandidates[index] = entryId;
        }

        return exactCandidates;
    }

    private static Dictionary<string, int[]> ReadExactIndex(
        byte[] data,
        int exactRowsOffset,
        int exactCount,
        int[] exactCandidates,
        string[] strings)
    {
        var exactIndex = new Dictionary<string, int[]>(StringComparer.Ordinal);
        for (var index = 0; index < exactCount; index++)
        {
            var offset = exactRowsOffset + index * 12;
            var text = ReadStringById(strings, ReadU32(data, offset), "match exact text");
            var start = ReadU32(data, offset + 4);
            var count = ReadU32(data, offset + 8);
            if (count > exactCandidates.Length || start > exactCandidates.Length - count)
                throw new InvalidOperationException("Match shard exact candidate range escapes the candidate table.");

            var candidates = new int[count];
            for (var candidateIndex = 0; candidateIndex < count; candidateIndex++)
            {
                candidates[candidateIndex] = exactCandidates[start + candidateIndex];
            }

            exactIndex[text] = candidates;
        }

        return exactIndex;
    }

    private static DialoguePattern[] ReadPatterns(
        byte[] data,
        int patternRowsOffset,
        int patternCount,
        int patternSegmentsOffset,
        int patternSegmentCount,
        string[] strings,
        int expectedEntryCount)
    {
        var patterns = new DialoguePattern[patternCount];
        var literals = new List<string>();
        var gaps = new List<DialogueHoles>();
        for (var index = 0; index < patternCount; index++)
        {
            var offset = patternRowsOffset + index * 16;
            var entryId = ReadU32(data, offset);
            var segmentStart = ReadU32(data, offset + 4);
            var segmentCount = ReadU16(data, offset + 8);
            var literalLength = ReadU32(data, offset + 12);
            if (entryId >= expectedEntryCount)
                throw new InvalidOperationException("Match shard pattern entry id is out of range.");

            if (segmentCount > patternSegmentCount || segmentStart > patternSegmentCount - segmentCount)
                throw new InvalidOperationException("Match shard pattern segment range escapes the segment table.");

            literals.Clear();
            gaps.Clear();
            var gap = default(DialogueHoles);
            for (var segmentIndex = 0; segmentIndex < segmentCount; segmentIndex++)
            {
                var segmentOffset = patternSegmentsOffset + (segmentStart + segmentIndex) * 4;
                var segment = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(segmentOffset, 4));
                if ((segment & HoleFlag) != 0)
                {
                    gap = gap.With((DialogueHoleKind)(segment & ~HoleFlag));
                    continue;
                }

                gaps.Add(gap);
                gap = default;
                literals.Add(ReadStringById(strings, (int)segment, "match pattern literal"));
            }

            gaps.Add(gap);
            if (literals.Count == 0 || literals.Sum(literal => literal.Length) != literalLength)
                throw new InvalidOperationException("Match shard pattern literal length does not match its segments.");

            patterns[index] = new DialoguePattern(entryId, literals.ToArray(), gaps.ToArray(), literalLength);
        }

        return patterns;
    }
}
