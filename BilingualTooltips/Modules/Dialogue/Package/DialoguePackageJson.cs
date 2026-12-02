using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BilingualTooltips.Modules.Dialogue.Package;

internal static class DialoguePackageJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    public static DialoguePackageManifest ReadPackageManifestFile(string manifestPath)
    {
        var manifestJson = ReadTextFileWithLimit(
            manifestPath,
            DialoguePackageLayout.MaxPackageManifestBytes,
            "dialogue package manifest");
        return DialoguePackageManifest.Parse(manifestJson, Options);
    }

    // old packages fail the full parse, but they still have format and formatVersion
    public static int? ReadPackageFormatVersion(string manifestPath)
    {
        var manifestJson = ReadTextFileWithLimit(
            manifestPath,
            DialoguePackageLayout.MaxPackageManifestBytes,
            "dialogue package manifest");
        using var document = JsonDocument.Parse(manifestJson);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("format", out var format)
            || format.ValueKind != JsonValueKind.String
            || format.GetString() != DialoguePackageManifest.ExpectedFormat
            || !root.TryGetProperty("formatVersion", out var formatVersion)
            || !formatVersion.TryGetInt32(out var value))
        {
            return null;
        }

        return value;
    }

    private static string ReadTextFileWithLimit(string path, long maxBytes, string name)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"{name} was not found.", path);

        var length = new FileInfo(path).Length;
        if (length > maxBytes)
            throw new InvalidOperationException($"{name} exceeds the hard limit of {DialoguePackageLayout.FormatBytes(maxBytes)}: {path}");

        return File.ReadAllText(path);
    }
}
