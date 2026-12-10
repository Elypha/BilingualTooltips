using System.IO;

namespace BilingualTooltips.Modules.Package;

internal static class PackageLimits
{
    public const long MaxInfoBytes = 1L * 1024 * 1024;
    public const long MaxDownloadBytes = 2L * 1024 * 1024 * 1024;
    public const long MaxExtractedBytes = 8L * 1024 * 1024 * 1024;
    public const long MaxFileBytes = 1L * 1024 * 1024 * 1024;
    public const int MaxArchiveEntries = 4096;

    public static long Copy(
        Stream source,
        Stream destination,
        long maxBytes,
        string name,
        CancellationToken cancellationToken = default,
        Action<long>? progress = null)
    {
        var buffer = new byte[1024 * 128];
        long total = 0;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var read = source.Read(buffer, 0, buffer.Length);
            if (read == 0) return total;

            total += read;
            if (total > maxBytes)
                throw new InvalidOperationException($"{name} is larger than {maxBytes:N0} bytes.");

            destination.Write(buffer, 0, read);
            progress?.Invoke(total);
        }
    }

    public static async Task<long> CopyAsync(
        Stream source,
        Stream destination,
        long maxBytes,
        string name,
        CancellationToken cancellationToken,
        Action<long>? progress = null)
    {
        var buffer = new byte[1024 * 128];
        long total = 0;
        while (true)
        {
            var read = await source.ReadAsync(buffer, cancellationToken);
            if (read == 0) return total;

            total += read;
            if (total > maxBytes)
                throw new InvalidOperationException($"{name} is larger than {maxBytes:N0} bytes.");

            await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            progress?.Invoke(total);
        }
    }
}
