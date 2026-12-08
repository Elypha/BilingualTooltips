using System.Buffers.Binary;
using BilingualTooltips.Configuration;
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
    private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);

    public static DialogueTemplate Empty { get; } = new(NoParts);

    private readonly IReadOnlyList<DialogueTemplatePart> _parts;

    private DialogueTemplate(IReadOnlyList<DialogueTemplatePart> parts)
    {
        _parts = parts;
    }

    public bool IsEmpty => _parts.Count == 0;

    internal static DialogueTemplate Read(ReadOnlySpan<byte> data)
    {
        if (data.Length == 0) return Empty;

        var offset = 0;
        var template = ReadTemplate(data, ref offset);
        if (offset != data.Length)
            throw new InvalidOperationException("Dialogue template has trailing bytes.");

        return template;
    }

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

    private static DialogueTemplate ReadTemplate(ReadOnlySpan<byte> data, ref int offset)
    {
        var count = ReadU32(data, ref offset, "template part count");
        if (count == 0) return Empty;

        var parts = new DialogueTemplatePart[count];
        for (var index = 0; index < count; index++)
        {
            var op = ReadByte(data, ref offset, "template op");
            parts[index] = op switch
            {
                TextOp => new TextPart(ReadString(data, ref offset)),
                PlayerNameOp => new PlayerNamePart(ReadByte(data, ref offset, "player name part")),
                GenderOp => ReadGenderPart(data, ref offset),
                _ => throw new InvalidOperationException($"Unsupported dialogue template op: {op}."),
            };
        }

        return new DialogueTemplate(parts);
    }

    private static GenderPart ReadGenderPart(ReadOnlySpan<byte> data, ref int offset)
    {
        var female = ReadNestedTemplate(data, ref offset, "female gender branch");
        var male = ReadNestedTemplate(data, ref offset, "male gender branch");
        return new GenderPart(female, male);
    }

    private static DialogueTemplate ReadNestedTemplate(ReadOnlySpan<byte> data, ref int offset, string name)
    {
        var length = ReadU32(data, ref offset, $"{name} length");
        Require(data, offset, length, name);
        var nestedOffset = 0;
        var template = length == 0
            ? Empty
            : ReadTemplate(data.Slice(offset, length), ref nestedOffset);
        if (nestedOffset != length)
            throw new InvalidOperationException($"Dialogue template {name} has trailing bytes.");

        offset += length;
        return template;
    }

    private static string ReadString(ReadOnlySpan<byte> data, ref int offset)
    {
        var length = ReadU32(data, ref offset, "text length");
        Require(data, offset, length, "template text");
        var value = StrictUtf8.GetString(data.Slice(offset, length));
        offset += length;
        return value;
    }

    private static byte ReadByte(ReadOnlySpan<byte> data, ref int offset, string name)
    {
        Require(data, offset, 1, name);
        return data[offset++];
    }

    private static int ReadU32(ReadOnlySpan<byte> data, ref int offset, string name)
    {
        Require(data, offset, 4, name);
        var value = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(offset, 4));
        if (value > int.MaxValue)
            throw new InvalidOperationException($"Dialogue template {name} is too large.");

        offset += 4;
        return (int)value;
    }

    private static void Require(ReadOnlySpan<byte> data, int offset, int length, string name)
    {
        if ((uint)offset > data.Length || (uint)length > data.Length - offset)
            throw new InvalidOperationException($"Dialogue template {name} escapes the payload.");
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
