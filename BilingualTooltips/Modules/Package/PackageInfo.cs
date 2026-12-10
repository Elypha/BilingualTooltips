using System.Text.Json;

namespace BilingualTooltips.Modules.Package;

// latest.json, also saved as installed.json after install
public sealed record PackageInfo(int BuildNumber, string? GameVersion, int EntryCount, string Path, string Sha256)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static PackageInfo Parse(string json)
    {
        var info = JsonSerializer.Deserialize<PackageInfo>(json, Options)
            ?? throw new InvalidOperationException("Package info is empty.");
        if (info.BuildNumber <= 0)
            throw new InvalidOperationException("Package info has no build number.");
        PackagePaths.ValidateRelative(info.Path);
        if (info.Sha256 is not { Length: 64 } || !info.Sha256.All(Uri.IsHexDigit))
            throw new InvalidOperationException("Package info has no SHA-256.");

        return info;
    }

    public string ToJson() => JsonSerializer.Serialize(this, Options);
}
