using BilingualTooltips.Modules.Package;

namespace BilingualTooltips.Modules.Dialogue.Data;

internal sealed class DialogueMatchShard
{
    private const uint HoleFlag = 0x80000000;

    private readonly Dictionary<string, int[]> _exactIndex;
    private readonly DialoguePattern[] _patterns;

    private DialogueMatchShard(Dictionary<string, int[]> exactIndex, DialoguePattern[] patterns)
    {
        _exactIndex = exactIndex;
        _patterns = patterns;
    }

    // a language the package doesn't have
    public static DialogueMatchShard Empty { get; } = new([], []);

    public static DialogueMatchShard Load(byte[] data, int entryCount)
    {
        var reader = new PackageReader(data);
        if (reader.Count() != entryCount)
            throw new InvalidOperationException("Match shard and entries have different entry counts.");

        var stringCount = reader.Count();
        var exactCount = reader.Count();
        var candidateCount = reader.Count();
        var patternCount = reader.Count();
        var segmentCount = reader.Count();
        var stringLengths = reader.Counts(stringCount);
        var exactRows = ReadPairs(ref reader, exactCount);
        var candidates = reader.Counts(candidateCount);
        var patternRows = ReadPairs(ref reader, patternCount);
        var segments = new uint[segmentCount];
        for (var index = 0; index < segmentCount; index++)
        {
            segments[index] = reader.U32();
        }

        var strings = reader.Utf8s(stringLengths);
        reader.End();

        var exactIndex = ReadExactIndex(exactRows, candidates, strings, entryCount);
        var patterns = ReadPatterns(patternRows, segments, strings, entryCount);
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

    private static (int Id, int Count)[] ReadPairs(ref PackageReader reader, int count)
    {
        var pairs = new (int, int)[count];
        for (var index = 0; index < count; index++)
        {
            pairs[index] = (reader.Count(), reader.Count());
        }

        return pairs;
    }

    // each row takes the next candidates in order
    private static Dictionary<string, int[]> ReadExactIndex(
        (int TextString, int Count)[] rows,
        int[] candidates,
        string[] strings,
        int entryCount)
    {
        var exactIndex = new Dictionary<string, int[]>(rows.Length, StringComparer.Ordinal);
        var next = 0;
        foreach (var (textString, count) in rows)
        {
            var rowCandidates = candidates.AsSpan(next, count).ToArray();
            next += count;
            if (rowCandidates.Any(entryId => entryId >= entryCount))
                throw new InvalidOperationException("Match shard candidate is not an entry.");

            exactIndex[strings[textString]] = rowCandidates;
        }

        if (next != candidates.Length)
            throw new InvalidOperationException("Match shard has candidates no row uses.");
        return exactIndex;
    }

    // each pattern takes the next segments in order
    private static DialoguePattern[] ReadPatterns(
        (int EntryId, int Count)[] rows,
        uint[] segments,
        string[] strings,
        int entryCount)
    {
        var patterns = new List<DialoguePattern>(rows.Length);
        var literals = new List<string>();
        var gaps = new List<DialogueHoles>();
        var next = 0;
        foreach (var (entryId, count) in rows)
        {
            if (entryId >= entryCount)
                throw new InvalidOperationException("Match shard pattern is not an entry.");

            literals.Clear();
            gaps.Clear();
            var gap = default(DialogueHoles);
            var newerHole = false;
            foreach (var segment in segments.AsSpan(next, count))
            {
                if ((segment & HoleFlag) != 0)
                {
                    var kind = (DialogueHoleKind)(segment & ~HoleFlag);
                    if (Enum.IsDefined(kind)) gap = gap.With(kind);
                    else newerHole = true;
                    continue;
                }

                gaps.Add(gap);
                gap = default;
                literals.Add(strings[segment]);
            }

            next += count;
            gaps.Add(gap);
            if (literals.Count == 0)
                throw new InvalidOperationException("Match shard pattern has no literal text.");

            // unknown hole kind from a newer package, can't tell how long it is so skip the pattern
            if (newerHole) continue;

            patterns.Add(new DialoguePattern(entryId, literals.ToArray(), gaps.ToArray(), literals.Sum(static literal => literal.Length)));
        }

        if (next != segments.Length)
            throw new InvalidOperationException("Match shard has segments no pattern uses.");
        return patterns.ToArray();
    }
}
