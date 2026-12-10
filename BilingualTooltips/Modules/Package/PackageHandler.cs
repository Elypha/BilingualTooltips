namespace BilingualTooltips.Modules.Package;

public sealed class PackageHandler : IDisposable
{
    private const string DefaultManifestUrl = "https://ffxiv.elypha.com/assets/bilingualtooltips/latest.json";

    private readonly BilingualTooltipsPlugin _plugin;
    private readonly PackageUpdater _updater = new();
    private readonly Lock _lock = new();

    private PackageInfo? _installed;
    private bool _installedRead;
    private bool _inUse;
    private Task? _task;
    private CancellationTokenSource? _cancellation;
    private volatile PackageInfo? _remote;
    private volatile string _operation = "";
    private volatile string _failure = "";
    private volatile bool _disposed;

    public PackageHandler(BilingualTooltipsPlugin plugin)
    {
        _plugin = plugin;
    }

    public PackageInfo? Installed
    {
        get
        {
            lock (_lock)
            {
                if (_installedRead) return _installed;

                // the settings window reads this every frame, so cache missing packages too
                _installedRead = true;
                _installed = PackageFiles.ReadInstalledInfo();
                return _installed;
            }
        }
    }

    public PackageInfo? Remote => _remote;
    public PackageUpdateProgress Progress => _updater.Progress;
    public string Operation => _operation;
    public string Failure => _failure;
    public bool UpdateNeeded => _remote is { } remote && (Installed is not { } installed || remote.BuildNumber > installed.BuildNumber);

    public string ManifestUrl
    {
        get
        {
            var url = _plugin.Config.PackageManifestUrl.Trim();
            return url.Length > 0 ? url : DefaultManifestUrl;
        }
    }

    public bool IsBusy
    {
        get
        {
            lock (_lock)
            {
                return _task is { IsCompleted: false };
            }
        }
    }

    public void Start()
    {
        lock (_lock)
        {
            _inUse = IsInUse();
        }

        CleanStaging();
        Check();
    }

    public void Dispose()
    {
        _disposed = true;
        lock (_lock)
        {
            _cancellation?.Cancel();
        }
    }

    // operations
    // --------------------------------
    public void Check() => Run("Checking for updates", "Update check failed.", async cancellationToken =>
    {
        _updater.Progress.Reset("Reading the package source");
        try
        {
            _remote = await _updater.FetchInfoAsync(ManifestUrl, cancellationToken);
        }
        catch
        {
            // a failed check means no update, e.g. while the server is down
            _remote = null;
            throw;
        }

        bool inUse;
        lock (_lock)
        {
            inUse = _inUse = IsInUse();
        }

        if (inUse && UpdateNeeded) OpenPanel();
    });

    public void Install() => Run("Updating package", "Package update failed.", async cancellationToken =>
    {
        var installed = await _updater.InstallAsync(ManifestUrl, cancellationToken);
        _remote = installed;
        lock (_lock)
        {
            _installedRead = false;
        }

        Service.Log.Info($"[PackageHandler] Installed build {installed.BuildNumber}");
        _plugin.DialogueStoreProvider.Invalidate();
        _plugin.GameTextStoreProvider.Invalidate();
    });

    public void Cancel()
    {
        lock (_lock)
        {
            _cancellation?.Cancel();
        }
    }

    private void Run(string name, string failure, Func<CancellationToken, Task> operation)
    {
        lock (_lock)
        {
            if (_disposed || _task is { IsCompleted: false }) return;

            _cancellation?.Dispose();
            var cancellation = _cancellation = new CancellationTokenSource();
            _operation = name;
            _failure = "";
            _task = Task.Run(async () =>
            {
                try
                {
                    await operation(cancellation.Token);
                }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
                {
                    CleanStaging();
                }
                catch (Exception ex)
                {
                    _failure = $"{failure} Check the plugin log for details.";
                    Service.Log.Warning(ex, $"[PackageHandler] {failure}");
                }
                finally
                {
                    _operation = "";
                }
            });
        }
    }

    private void CleanStaging()
    {
        try
        {
            _updater.CleanStaging();
        }
        catch (Exception ex)
        {
            Service.Log.Warning(ex, "[PackageHandler] Failed to clean the package staging folder");
        }
    }

    // opening the panel
    // --------------------------------
    // call after anything that can start or stop using the package
    public void OnUsageChanged()
    {
        var inUse = IsInUse();
        bool started;
        lock (_lock)
        {
            started = inUse && !_inUse;
            _inUse = inUse;
        }

        if (started && UpdateNeeded) OpenPanel();
    }

    private bool IsInUse() => _plugin.Config.TalkDialogueEnabled || _plugin.GameTextStoreProvider.IsInUse;

    private void OpenPanel()
    {
        if (_disposed) return;

        _ = Service.Framework.RunOnFrameworkThread(() =>
        {
            if (!_disposed) _plugin.ConfigWindow.OpenResources();
        });
    }
}
