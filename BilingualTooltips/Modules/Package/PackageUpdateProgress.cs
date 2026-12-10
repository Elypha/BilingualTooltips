namespace BilingualTooltips.Modules.Package;

public sealed class PackageUpdateProgress
{
    private readonly Lock _lock = new();
    private string _status = "Idle";
    private long _bytesDownloaded;
    private long? _totalBytes;

    public string Status
    {
        get
        {
            lock (_lock) return _status;
        }
        set
        {
            lock (_lock) _status = value;
        }
    }

    public long BytesDownloaded
    {
        get
        {
            lock (_lock) return _bytesDownloaded;
        }
        set
        {
            lock (_lock) _bytesDownloaded = value;
        }
    }

    public long? TotalBytes
    {
        get
        {
            lock (_lock) return _totalBytes;
        }
        set
        {
            lock (_lock) _totalBytes = value;
        }
    }

    public float Fraction
    {
        get
        {
            lock (_lock)
            {
                return _totalBytes is not > 0
                    ? 0
                    : Math.Clamp((float)((double)_bytesDownloaded / _totalBytes.Value), 0, 1);
            }
        }
    }

    public void Reset(string status)
    {
        lock (_lock)
        {
            _status = status;
            _bytesDownloaded = 0;
            _totalBytes = null;
        }
    }
}
