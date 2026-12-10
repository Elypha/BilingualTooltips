using System.IO;
using ZstdSharp;

namespace BilingualTooltips.Modules.Package;

internal static class PackageFiles
{
    public static PackageInfo? ReadInstalledInfo()
    {
        var path = PackagePaths.InstalledInfo;
        return File.Exists(path) ? PackageInfo.Parse(File.ReadAllText(path)) : null;
    }

    // null when the installed package doesn't have the file
    public static byte[]? Read(string relativePath)
    {
        var path = PackagePaths.Resolve(PackagePaths.Active, PackagePaths.Installed(relativePath));
        if (!File.Exists(path)) return null;

        using var input = File.OpenRead(path);
        using var zstd = new DecompressionStream(input, bufferSize: 0, checkEndOfStream: true, leaveOpen: false);
        using var output = new MemoryStream();
        PackageLimits.Copy(zstd, output, PackageLimits.MaxFileBytes, relativePath);
        return output.ToArray();
    }
}
