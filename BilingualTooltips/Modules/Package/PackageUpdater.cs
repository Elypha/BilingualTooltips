using System.Formats.Tar;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using ZstdSharp;

namespace BilingualTooltips.Modules.Package;

public sealed class PackageUpdater
{
    private const int InstalledCompressionLevel = 1;
    private static readonly HttpClient HttpClient = new();

    public PackageUpdateProgress Progress { get; } = new();

    public async Task<PackageInfo> FetchInfoAsync(string url, CancellationToken cancellationToken = default)
    {
        using var response = await HttpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var output = new MemoryStream();
        await PackageLimits.CopyAsync(source, output, PackageLimits.MaxInfoBytes, "Package info", cancellationToken);
        return PackageInfo.Parse(Encoding.UTF8.GetString(output.ToArray()));
    }

    public async Task<PackageInfo> InstallAsync(string url, CancellationToken cancellationToken)
    {
        Progress.Reset("Checking the latest package");
        var info = await FetchInfoAsync(url, cancellationToken);

        Progress.Status = "Downloading package";
        Directory.CreateDirectory(PackagePaths.Root);
        await DownloadAsync(new Uri(new Uri(url, UriKind.Absolute), info.Path), cancellationToken);

        Progress.Status = "Verifying package";
        if (!string.Equals(Sha256(PackagePaths.Download), info.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Downloaded package doesn't match its SHA-256.");

        Progress.Status = "Extracting package";
        Extract(PackagePaths.Download, PackagePaths.Staging, cancellationToken);
        File.Delete(PackagePaths.Download);
        File.WriteAllText(PackagePaths.InstalledInfoIn(PackagePaths.Staging), info.ToJson());

        Progress.Status = "Activating package";
        Activate();
        Progress.Status = "Installed";
        return info;
    }

    public void CleanStaging()
    {
        if (Directory.Exists(PackagePaths.Staging)) Directory.Delete(PackagePaths.Staging, true);
        if (File.Exists(PackagePaths.Download)) File.Delete(PackagePaths.Download);
    }

    private async Task DownloadAsync(Uri uri, CancellationToken cancellationToken)
    {
        using var response = await HttpClient.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        Progress.TotalBytes = response.Content.Headers.ContentLength;

        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using var target = File.Create(PackagePaths.Download);
        await PackageLimits.CopyAsync(
            source,
            target,
            PackageLimits.MaxDownloadBytes,
            "Package download",
            cancellationToken,
            bytes => Progress.BytesDownloaded = bytes);
    }

    private static void Extract(string archivePath, string directory, CancellationToken cancellationToken)
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
        Directory.CreateDirectory(directory);

        using var archive = File.OpenRead(archivePath);
        using var zstd = new DecompressionStream(archive, bufferSize: 0, checkEndOfStream: true, leaveOpen: false);
        using var tar = new TarReader(zstd, leaveOpen: false);
        var entries = 0;
        long extracted = 0;
        while (tar.GetNextEntry() is { } entry)
        {
            if (++entries > PackageLimits.MaxArchiveEntries)
                throw new InvalidOperationException($"Package has more than {PackageLimits.MaxArchiveEntries} entries.");
            if (entry.EntryType is TarEntryType.Directory) continue;
            if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile))
                throw new InvalidOperationException($"Package has a {entry.EntryType} entry: {entry.Name}");

            var relativePath = entry.Name.Replace('\\', '/');
            var target = PackagePaths.Resolve(directory, PackagePaths.Installed(relativePath));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using var output = File.Create(target);
            using var compressor = new CompressionStream(output, InstalledCompressionLevel);
            if (entry.DataStream != null)
                extracted += PackageLimits.Copy(entry.DataStream, compressor, PackageLimits.MaxFileBytes, relativePath, cancellationToken);
            if (extracted > PackageLimits.MaxExtractedBytes)
                throw new InvalidOperationException($"Package is larger than {PackageLimits.MaxExtractedBytes:N0} bytes once extracted.");
        }
    }

    private static void Activate()
    {
        if (Directory.Exists(PackagePaths.Previous)) Directory.Delete(PackagePaths.Previous, true);

        var movedActive = false;
        if (Directory.Exists(PackagePaths.Active))
        {
            Directory.Move(PackagePaths.Active, PackagePaths.Previous);
            movedActive = true;
        }

        try
        {
            Directory.Move(PackagePaths.Staging, PackagePaths.Active);
        }
        catch
        {
            if (movedActive) Directory.Move(PackagePaths.Previous, PackagePaths.Active);
            throw;
        }

        // the new package is already in place, a leftover old one goes next time
        try
        {
            if (movedActive) Directory.Delete(PackagePaths.Previous, true);
        }
        catch (Exception ex)
        {
            Service.Log.Warning(ex, "[PackageUpdater] Failed to delete the previous package");
        }
    }

    private static string Sha256(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }
}
