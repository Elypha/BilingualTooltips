using System.IO;

namespace BilingualTooltips.Modules.Package;

internal static class PackagePaths
{
    public const string EntriesFile = "dialogue/entries.bttbin";

    // old name from when it only had dialogue, renaming would leave the old folder behind
    public static string Root => Path.Combine(Service.PluginInterface.GetPluginConfigDirectory(), "DialoguePackage");
    public static string Active => Path.Combine(Root, "active");
    public static string Previous => Path.Combine(Root, "previous");
    public static string Staging => Path.Combine(Root, "staging");
    public static string Download => Path.Combine(Root, "download.tar.zst");
    public static string InstalledInfo => InstalledInfoIn(Active);

    public static string InstalledInfoIn(string directory) => Path.Combine(directory, "installed.json");

    public static string TemplateFile(BttLanguage language) => $"dialogue/template/{language.ToPackageCode()}.bttbin";
    public static string MatchFile(BttLanguage language) => $"dialogue/match/{language.ToPackageCode()}.bttbin";
    public static string TextsFile(BttLanguage language) => $"texts/{language.ToPackageCode()}.bttbin";

    // installed files are each compressed on their own
    public static string Installed(string relativePath) => relativePath + ".zst";

    // paths come from the pointer and the archive, keep them inside the directory
    public static string Resolve(string directory, string relativePath)
    {
        ValidateRelative(relativePath);
        var root = Path.GetFullPath(directory);
        if (!root.EndsWith(Path.DirectorySeparatorChar)) root += Path.DirectorySeparatorChar;

        var fullPath = Path.GetFullPath(Path.Combine(root, relativePath));
        if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Package path escapes its directory: {relativePath}");

        return fullPath;
    }

    public static void ValidateRelative(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath)
            || Path.IsPathRooted(relativePath)
            || Uri.TryCreate(relativePath, UriKind.Absolute, out _)
            || relativePath.Replace('\\', '/').Split('/').Any(static part => part is "" or "." or ".."))
        {
            throw new InvalidOperationException($"Unsafe package path: {relativePath}");
        }
    }
}
