namespace BilingualTooltips.Modules.Dialogue.Data;

// same values as the hole kinds in the package
internal enum DialogueHoleKind
{
    PlayerName = 1,
    Value = 2,
    Text = 3,
    SoftHyphen = 4,
}

// holes between two literals, or before the first / after the last one
internal readonly record struct DialogueHoles(int PlayerNames, int Values, int Texts, int SoftHyphens)
{
    // max length one hole can show, character names are at most 21 chars
    private const int PlayerNameLength = 21;
    private const int ValueLength = 24;
    private const int TextLength = 64;

    private int Count => PlayerNames + Values + Texts + SoftHyphens;
    private int MaxContentLength => PlayerNames * PlayerNameLength + Values * ValueLength + Texts * TextLength + SoftHyphens;

    public bool IsEmpty => Count == 0;

    // +2 per hole for the whitespace around it, literals are trimmed next to holes
    public int MaxSpan => MaxContentLength + Count * 2;

    public DialogueHoles With(DialogueHoleKind kind) => kind switch
    {
        DialogueHoleKind.PlayerName => this with { PlayerNames = PlayerNames + 1 },
        DialogueHoleKind.Value => this with { Values = Values + 1 },
        DialogueHoleKind.Text => this with { Texts = Texts + 1 },
        DialogueHoleKind.SoftHyphen => this with { SoftHyphens = SoftHyphens + 1 },
        _ => throw new InvalidOperationException($"Unsupported dialogue pattern hole kind: {(int)kind}."),
    };

    public bool Fits(ReadOnlySpan<char> displayed, DialoguePlayerName playerName)
    {
        var content = displayed.Trim();
        if (IsEmpty) return displayed.IsEmpty;

        // soft hyphen shows nothing, or "-" where the line wraps
        if (Count == SoftHyphens) return content.IsEmpty || content is "-";

        if (Count == PlayerNames && PlayerNames == 1 && playerName.IsKnown) return playerName.IsNameOrPart(content);

        return content.Length <= MaxContentLength;
    }
}

// Gaps has one more element than Literals
internal sealed record DialoguePattern(int EntryId, string[] Literals, DialogueHoles[] Gaps, int LiteralLength)
{
    // has to explain the whole line, not just contain the literals
    public bool Matches(string text, DialoguePlayerName playerName) => Place(text, 0, 0, playerName);

    private bool Place(string text, int literalIndex, int position, DialoguePlayerName playerName)
    {
        var gap = Gaps[literalIndex];
        if (literalIndex == Literals.Length) return gap.Fits(text.AsSpan(position), playerName);

        var literal = Literals[literalIndex];
        var limit = Math.Min(text.Length - literal.Length, position + gap.MaxSpan);
        for (var at = text.IndexOf(literal, position, StringComparison.Ordinal);
             at >= 0 && at <= limit;
             at = at < limit ? text.IndexOf(literal, at + 1, StringComparison.Ordinal) : -1)
        {
            if (gap.Fits(text.AsSpan(position, at - position), playerName)
                && Place(text, literalIndex + 1, at + literal.Length, playerName))
            {
                return true;
            }
        }

        return false;
    }
}

// a name hole can only be the logged-in character's name
internal readonly record struct DialoguePlayerName(string FullName)
{
    public bool IsKnown => FullName.Length > 0;

    public bool IsNameOrPart(ReadOnlySpan<char> text)
    {
        if (text.SequenceEqual(FullName)) return true;

        var space = FullName.IndexOf(' ');
        return space > 0
            && (text.SequenceEqual(FullName.AsSpan(0, space)) || text.SequenceEqual(FullName.AsSpan(space + 1)));
    }
}
