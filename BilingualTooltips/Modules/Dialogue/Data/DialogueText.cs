using System.Text;
using Lumina.Text.Payloads;
using Lumina.Text.ReadOnly;

namespace BilingualTooltips.Modules.Dialogue.Data;

internal static class DialogueText
{
    // has to give the same text as the exporter, otherwise exact matching misses
    public static string ExtractDisplayedText(ReadOnlySeStringSpan text)
    {
        var builder = new StringBuilder();
        AppendDisplayedText(builder, text);
        return builder.ToString();
    }

    private static void AppendDisplayedText(StringBuilder builder, ReadOnlySeStringSpan text)
    {
        foreach (var payload in text)
        {
            if (payload.Type == ReadOnlySePayloadType.Text)
            {
                builder.Append(Encoding.UTF8.GetString(payload.Body));
                continue;
            }

            switch (payload.MacroCode)
            {
                case MacroCode.NewLine:
                    builder.Append('\n');
                    break;
                case MacroCode.NonBreakingSpace:
                    builder.Append('\u00a0');
                    break;
                case MacroCode.Hyphen:
                    builder.Append('–');
                    break;
                case MacroCode.Ruby when payload.TryGetExpression(out var baseText) && baseText.TryGetString(out var baseString):
                    // furigana, keep the base text
                    AppendDisplayedText(builder, baseString);
                    break;
                // the rest (soft hyphen, colour, italics...) has no text
            }
        }
    }

    public static string NormaliseRenderedText(string text) => text
        .Replace("\r\n", "\n")
        .Replace('\r', '\n')
        .Replace('\u00a0', ' ') // NBSP to space
        .Trim();

    public static string NormaliseMatchText(string text) =>
        NormaliseRenderedText(text)
            // alphabetic writing systems have dynamic line breaks added at runtime
            // character-based languages (ja, zh) doesn't have the issue
            .Replace('\n', ' ')
            .CollapseAsciiWhitespace();

    private static string CollapseAsciiWhitespace(this string text)
    {
        var output = new StringBuilder(text.Length);
        var previousWasSpace = false;
        foreach (var character in text)
        {
            if (character is ' ' or '\t')
            {
                if (previousWasSpace) continue;
                output.Append(' ');
                previousWasSpace = true;
                continue;
            }

            output.Append(character);
            previousWasSpace = false;
        }

        return output.ToString().Trim();
    }

    public static bool OrderedTokenMatch(string text, IReadOnlyList<string> tokens)
    {
        var index = 0;
        foreach (var token in tokens)
        {
            var next = text.IndexOf(token, index, StringComparison.Ordinal);
            if (next < 0) return false;
            index = next + token.Length;
        }

        return true;
    }
}
