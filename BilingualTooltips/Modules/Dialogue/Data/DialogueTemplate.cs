using BilingualTooltips.Configuration;
using BilingualTooltips.Modules.Package;
using Dalamud.Game.Player;

namespace BilingualTooltips.Modules.Dialogue.Data;

public enum BttDialogueGender
{
    CurrentCharacter,
    Male,
    Female,
}

public static class BttDialogueGenderExtensions
{
    public static string DisplayName(this BttDialogueGender gender) => gender switch
    {
        BttDialogueGender.CurrentCharacter => "Current character",
        BttDialogueGender.Male => "Male",
        BttDialogueGender.Female => "Female",
        _ => gender.ToString(),
    };
}

public sealed class DialogueTemplate
{
    private const byte TextOp = 1;
    private const byte PlayerNameOp = 2;
    private const byte GenderOp = 3;

    private static readonly DialogueTemplatePart[] NoParts = [];

    public static DialogueTemplate Empty { get; } = new(NoParts);

    private readonly IReadOnlyList<DialogueTemplatePart> _parts;

    private DialogueTemplate(IReadOnlyList<DialogueTemplatePart> parts)
    {
        _parts = parts;
    }

    public bool IsEmpty => _parts.Count == 0;

    // unknown op from a newer package. ops have no length so can't skip it, drop the whole line
    internal static DialogueTemplate Read(ReadOnlySpan<byte> data) => ReadTemplate(data) ?? Empty;

    internal string Render(DialogueRenderProfile profile)
    {
        if (_parts.Count == 0) return "";

        var builder = new StringBuilder();
        AppendTo(builder, profile);
        return builder.ToString();
    }

    private void AppendTo(StringBuilder builder, DialogueRenderProfile profile)
    {
        foreach (var part in _parts)
        {
            part.AppendTo(builder, profile);
        }
    }

    // no part count, read till the end. null when it has an unknown op
    private static DialogueTemplate? ReadTemplate(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty) return Empty;

        var reader = new PackageReader(data);
        var parts = new List<DialogueTemplatePart>();
        while (!reader.AtEnd)
        {
            DialogueTemplatePart? part = reader.U8() switch
            {
                TextOp => new TextPart(reader.Utf8(reader.Count())),
                PlayerNameOp => new PlayerNamePart(reader.U8()),
                GenderOp => ReadGenderPart(ref reader),
                _ => null,
            };
            if (part == null) return null;

            parts.Add(part);
        }

        return new DialogueTemplate(parts);
    }

    private static GenderPart? ReadGenderPart(ref PackageReader reader)
    {
        var female = ReadTemplate(reader.Bytes(reader.Count()));
        var male = ReadTemplate(reader.Bytes(reader.Count()));
        return female == null || male == null ? null : new GenderPart(female, male);
    }

    private abstract class DialogueTemplatePart
    {
        public abstract void AppendTo(StringBuilder builder, DialogueRenderProfile profile);
    }

    private sealed class TextPart(string value) : DialogueTemplatePart
    {
        public override void AppendTo(StringBuilder builder, DialogueRenderProfile profile)
            => builder.Append(value);
    }

    // part 0 = full name, n = nth word (same as the game's Split)
    private sealed class PlayerNamePart(int part) : DialogueTemplatePart
    {
        public override void AppendTo(StringBuilder builder, DialogueRenderProfile profile)
        {
            var words = profile.PlayerName.Split(' ');
            // e.g. only a first name is set, show it as is
            builder.Append(part > 0 && part <= words.Length ? words[part - 1] : profile.PlayerName);
        }
    }

    private sealed class GenderPart(DialogueTemplate female, DialogueTemplate male) : DialogueTemplatePart
    {
        public override void AppendTo(StringBuilder builder, DialogueRenderProfile profile)
            => (profile.IsMale ? male : female).AppendTo(builder, profile);
    }
}

internal readonly record struct DialogueRenderProfile(string PlayerName, bool IsMale)
{
    private const string UnknownPlayerName = "{object:1}";

    // reads PlayerState, call it on the framework thread
    public static DialogueRenderProfile Current(BilingualTooltipsConfig config)
    {
        var player = Service.PlayerState;
        var playerName = JoinName(config.TalkDialogueRenderProfileFirstName, config.TalkDialogueRenderProfileLastName);
        if (playerName.Length == 0 && player.IsLoaded) playerName = player.CharacterName.Trim();
        if (playerName.Length == 0) playerName = UnknownPlayerName;

        // not logged in: female, same as the first branch in the package
        var isMale = config.TalkDialogueRenderProfileGender switch
        {
            BttDialogueGender.Male => true,
            BttDialogueGender.Female => false,
            _ => player.IsLoaded && player.Sex == Sex.Male,
        };

        return new DialogueRenderProfile(playerName, isMale);
    }

    private static string JoinName(string firstName, string lastName) =>
        string.Join(' ', new[] { firstName.Trim(), lastName.Trim() }.Where(static part => part.Length > 0));
}
