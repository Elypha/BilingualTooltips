using BilingualTooltips.Modules.Dialogue.Data;
using BilingualTooltips.Modules.Dialogue.Package;
using BilingualTooltips.Modules.GameText;
using BilingualTooltips.Modules.Lookup;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Text.ReadOnly;

namespace BilingualTooltips.Modules.Dialogue;

public sealed class DialogueHandler : IDisposable
{
    private const string TalkAddonName = "Talk";

    private const string DefaultVersionManifestUrl =
        "https://ffxiv.elypha.com/assets/bilingualtooltips/latest.json";

    private readonly BilingualTooltipsPlugin _plugin;
    private readonly DialoguePackageUpdater _packageUpdater = new();

    private readonly Lock _operationLock = new();
    private readonly Lock _updateCheckLock = new();
    private readonly Lock _packageInfoLock = new();
    private DialoguePackageInfo? _activePackageInfo;
    private string? _activePackageInfoPath;
    private bool _packageInfoRead;

    private volatile DialogueTranslationState _state = new();
    private volatile string _dataStatus = "Not loaded";
    private volatile string _operationName = "";
    private volatile string _packageUpdateStatus = "Not checked";
    private volatile string _packageFailureMessage = "";
    private volatile bool _disposed;
    private volatile DialogueRemotePackageInfo? _remotePackageInfo;

    private string _lastSpeakerName = "";
    private string _lastText = "";
    private long _requestSequence;
    private int _observedStoreGeneration;
    private bool _talkAddonVisible;

    private Task? _operationTask;
    private Task? _updateCheckTask;
    private CancellationTokenSource? _operationCancellationTokenSource;
    private bool _unloadAfterCurrentOperation;

    public DialogueTranslationState State => _state;
    public string DataStatus => IsDataOperationRunning ? _dataStatus : _plugin.DialogueStoreProvider.Status;
    public string OperationName => _operationName;
    public string PackageUpdateStatus => _packageUpdateStatus;
    public string PackageFailureMessage => _packageFailureMessage;
    public string PackageSummary => _plugin.DialogueStoreProvider.PackageSummary;
    public string DataPath => _plugin.DialogueStoreProvider.DataPath;
    public bool IsStoreLoaded => _plugin.DialogueStoreProvider.IsStoreLoaded;

    public bool IsDataOperationRunning
    {
        get
        {
            lock (_operationLock)
            {
                return _operationTask is { IsCompleted: false };
            }
        }
    }

    public bool IsPackageUpdateCheckRunning
    {
        get
        {
            lock (_updateCheckLock)
            {
                return _updateCheckTask is { IsCompleted: false };
            }
        }
    }

    public bool CanCancelDataOperation
    {
        get
        {
            lock (_operationLock)
            {
                return _operationCancellationTokenSource is { IsCancellationRequested: false }
                    && _operationTask is { IsCompleted: false };
            }
        }
    }

    public bool CanChangeTalkDialogueEnabled => !IsDataOperationRunning;
    public DialoguePackageUpdateProgress PackageUpdateProgress => _packageUpdater.Progress;
    public DialoguePackageInfo? ActivePackageInfo
    {
        get
        {
            lock (_packageInfoLock)
            {
                var path = _plugin.Config.TalkDialogueDataPath;
                if (!_packageInfoRead || !string.Equals(path, _activePackageInfoPath, StringComparison.Ordinal))
                {
                    // the settings window reads this every frame, so cache missing packages too
                    _activePackageInfo = DialogueStore.TryReadPackageInfo(path);
                    _activePackageInfoPath = path;
                    _packageInfoRead = true;
                }

                return _activePackageInfo;
            }
        }
    }
    public DialogueRemotePackageInfo? RemotePackageInfo => _remotePackageInfo;
    public string ActivePackageManifestPath => DialoguePaths.UserActivePackageManifestPath;

    public string EffectiveVersionManifestUrl
    {
        get
        {
            var overrideUrl = _plugin.Config.TalkDialogueVersionManifestUrl.Trim();
            return string.IsNullOrWhiteSpace(overrideUrl) ? DefaultVersionManifestUrl : overrideUrl;
        }
    }

    public bool HasVersionManifestUrl => !string.IsNullOrWhiteSpace(EffectiveVersionManifestUrl);

    public DialogueHandler(BilingualTooltipsPlugin plugin)
    {
        _plugin = plugin;
    }

    // state publication
    // --------------------------------
    private void PublishState(DialogueTranslationState state) => _state = state;

    private void PublishSearchingState(string speakerName, string text)
    {
        PublishState(new DialogueTranslationState
        {
            Status = DialogueTranslationStatus.Searching,
            SpeakerName = speakerName,
            SourceText = text,
        });
    }

    private void PublishLoadingState()
    {
        PublishState(new DialogueTranslationState
        {
            Status = DialogueTranslationStatus.Loading,
        });
    }

    private void PublishIdleState()
    {
        PublishState(new DialogueTranslationState
        {
            Status = DialogueTranslationStatus.Idle,
        });
    }

    // plugin lifecycle and Talk requirements
    // --------------------------------
    public void StartHook()
    {
        Service.AddonLifecycle.RegisterListener(AddonEvent.PreUpdate, TalkAddonName, TalkVisibilityHandler);
        Service.AddonLifecycle.RegisterListener(AddonEvent.PreDraw, TalkAddonName, TalkDrawHandler);
        Service.AddonLifecycle.RegisterListener(AddonEvent.PreHide, TalkAddonName, TalkCloseHandler);
        Service.AddonLifecycle.RegisterListener(AddonEvent.PreFinalize, TalkAddonName, TalkCloseHandler);
        CleanStalePackageStaging();
        CheckForPackageUpdate();

        if (_plugin.Config.TalkDialogueEnabled)
        {
            LoadStore();
        }
    }

    public void OnFrameUpdate()
    {
        if (_disposed) return;
        if (!_plugin.Config.TalkDialogueEnabled) return;

        var generation = _plugin.DialogueStoreProvider.Generation;
        if (generation == _observedStoreGeneration) return;
        _observedStoreGeneration = generation;

        if (!TryCreateCurrentTalkTranslationRequest(out var sequence, out var speakerName, out var text))
            return;

        PublishSearchingState(speakerName, text);
        var player = CurrentPlayer();
        _ = Task.Run(() => UpdateTranslation(sequence, speakerName, text, player));
    }

    public void StopHook()
    {
        Service.AddonLifecycle.UnregisterListener(AddonEvent.PreUpdate, TalkAddonName, TalkVisibilityHandler);
        Service.AddonLifecycle.UnregisterListener(AddonEvent.PreDraw, TalkAddonName, TalkDrawHandler);
        Service.AddonLifecycle.UnregisterListener(AddonEvent.PreHide, TalkAddonName, TalkCloseHandler);
        Service.AddonLifecycle.UnregisterListener(AddonEvent.PreFinalize, TalkAddonName, TalkCloseHandler);
        _talkAddonVisible = false;
    }

    public void Dispose()
    {
        _disposed = true;
        StopHook();
        lock (_operationLock)
        {
            _unloadAfterCurrentOperation = false;
            _operationCancellationTokenSource?.Cancel();
        }
    }

    public void OnTalkDialogueEnabledChanged(bool enabled)
    {
        if (enabled)
        {
            LoadStore();
            return;
        }

        _talkAddonVisible = false;
        _plugin.DialogueTranslationWindow.IsOpen = false;
        UnloadStore();
    }

    public void LoadStore()
    {
        _observedStoreGeneration = _plugin.DialogueStoreProvider.Generation;
        SetTalkRequirement();
        if (TryCreateCurrentTalkTranslationRequest(out var sequence, out var speakerName, out var text))
        {
            PublishSearchingState(speakerName, text);
            UpdateTranslation(sequence, speakerName, text, CurrentPlayer());
            return;
        }

        PublishLoadingState();
    }

    public void ReloadStore()
    {
        InvalidatePackageInfo();
        _plugin.ItemTextStoreProvider.Invalidate();
        _plugin.ActionTextStoreProvider.Invalidate();
        _plugin.ContentTextStoreProvider.Invalidate();
        _plugin.DialogueStoreProvider.Invalidate();
        if (_plugin.Config.TalkDialogueEnabled)
        {
            LoadStore();
            return;
        }

        ClearTalkRequirement("Not loaded");
    }

    public void OnTalkDialogueLanguagesChanged()
    {
        if (!_plugin.Config.TalkDialogueEnabled) return;

        SetTalkRequirement();
        if (!TryCreateCurrentTalkTranslationRequest(out var sequence, out var speakerName, out var text)) return;
        PublishSearchingState(speakerName, text);
        UpdateTranslation(sequence, speakerName, text, CurrentPlayer());
    }

    public void UnloadStore()
    {
        lock (_operationLock)
        {
            if (_operationTask is { IsCompleted: false })
            {
                _unloadAfterCurrentOperation = true;
                _dataStatus = "Unload pending";
                return;
            }
        }

        ClearTalkRequirement("Not loaded");
    }

    // package resources
    // --------------------------------
    private void InvalidatePackageInfo()
    {
        lock (_packageInfoLock)
        {
            _packageInfoRead = false;
        }
    }

    public void ResetDataOperation()
    {
        lock (_operationLock)
        {
            if (_operationTask is not { IsCompleted: false })
            {
                _packageFailureMessage = "";
                _packageUpdateStatus = "Idle";
                _packageUpdater.Progress.Reset("Idle");
                return;
            }

            _unloadAfterCurrentOperation = false;
            _operationCancellationTokenSource?.Cancel();
            _dataStatus = $"Cancelling {_operationName}";
            _packageUpdateStatus = "Cancelling";
            _packageFailureMessage = "";
        }
    }

    public void DownloadPackageFromConfiguredUrl()
    {
        var versionManifestUrl = EffectiveVersionManifestUrl;
        if (string.IsNullOrWhiteSpace(versionManifestUrl))
        {
            _dataStatus = "No package source configured";
            RequestResourcePanelOpen();
            return;
        }

        _ = StartExclusiveOperation("Updating package", async cancellationToken =>
        {
            _packageFailureMessage = "";
            _dataStatus = "Downloading package";
            var result = await _packageUpdater.DownloadToActivePackageAsync(versionManifestUrl, cancellationToken);
            InvalidatePackageInfo();
            Service.Log.Info($"[DialogueHandler] {result}");
            _packageUpdateStatus = result;
            _plugin.DialogueStoreProvider.Invalidate();
            _plugin.ItemTextStoreProvider.Invalidate();
            _plugin.ActionTextStoreProvider.Invalidate();
            _plugin.ContentTextStoreProvider.Invalidate();

            if (_plugin.Config.TalkDialogueEnabled)
                SetTalkRequirement();
            else
                ClearTalkRequirement(result);
        });
    }

    public void CheckForPackageUpdate()
    {
        if (_disposed) return;

        if (string.IsNullOrWhiteSpace(EffectiveVersionManifestUrl))
        {
            _packageUpdateStatus = "No package source configured";
            return;
        }

        if (IsPackageUpdateCheckRunning) return;

        lock (_updateCheckLock)
        {
            if (_updateCheckTask is { IsCompleted: false })
                return;

            InvalidatePackageInfo();
            _updateCheckTask = Task.Run(CheckForPackageUpdateCore);
        }
    }

    private async Task CheckForPackageUpdateCore()
    {
        try
        {
            if (_disposed) return;

            _packageFailureMessage = "";
            if (!string.IsNullOrWhiteSpace(_plugin.Config.TalkDialogueDataPath))
            {
                _packageUpdateStatus = "Custom dialogue package path active";
                return;
            }

            _packageUpdateStatus = "Checking for dialogue package updates";
            var remote = await _packageUpdater.FetchRemotePackageInfoAsync(EffectiveVersionManifestUrl);
            if (_disposed) return;

            _remotePackageInfo = remote;

            var active = ActivePackageInfo;
            if (active == null)
            {
                _packageUpdateStatus = "No dialogue package installed";
                RequestResourcePanelOpen();
                return;
            }

            if (active.IsOutdatedFormat)
            {
                _packageUpdateStatus = "Installed resource package is outdated";
                RequestResourcePanelOpen();
                return;
            }

            if (active.BuildNumber == null)
            {
                _packageUpdateStatus = "Installed dialogue package has no build number";
                RequestResourcePanelOpen();
                return;
            }

            if (remote.BuildNumber > active.BuildNumber.Value)
            {
                _packageUpdateStatus = $"Update available: build {active.BuildNumber.Value} -> {remote.BuildNumber}";
                RequestResourcePanelOpen();
                return;
            }

            _packageUpdateStatus = $"Up to date: build {active.BuildNumber.Value}";
        }
        catch (Exception ex)
        {
            _packageUpdateStatus = "Dialogue package update check failed";
            _packageFailureMessage = "Update check failed. Check the plugin log for details.";
            Service.Log.Warning(ex, "[DialogueHandler] Dialogue package update check failed");
        }
    }

    private bool StartExclusiveOperation(string name, Func<CancellationToken, Task> operation)
    {
        if (_disposed) return false;

        lock (_operationLock)
        {
            if (_disposed) return false;

            if (_operationTask is { IsCompleted: false })
            {
                _dataStatus = $"Busy: {_operationName}";
                return false;
            }

            _operationName = name;
            _dataStatus = name;
            _operationCancellationTokenSource?.Dispose();
            _operationCancellationTokenSource = new CancellationTokenSource();
            var cancellationTokenSource = _operationCancellationTokenSource;
            // The wrapper must always run its finally cleanup; cancellation belongs inside operation().
            _operationTask = Task.Run(
                async () =>
                {
                    try
                    {
                        await operation(cancellationTokenSource.Token);
                    }
                    catch (OperationCanceledException) when (cancellationTokenSource.IsCancellationRequested)
                    {
                        CleanStalePackageStaging();
                        _dataStatus = $"{name} cancelled";
                        _packageUpdateStatus = "Cancelled";
                        _packageFailureMessage = "";
                        _packageUpdater.Progress.Reset("Cancelled");
                    }
                    catch (Exception ex)
                    {
                        _dataStatus = $"{name} failed";
                        _packageFailureMessage = $"{name} failed. Check the plugin log for details.";
                        PublishState(new DialogueTranslationState
                        {
                            Status = DialogueTranslationStatus.Error,
                            SourceText = State.SourceText,
                            SpeakerName = State.SpeakerName,
                        });
                        Service.Log.Error(ex, $"[DialogueHandler] {name} failed");
                        if (!_disposed)
                        {
                            RequestResourcePanelOpen();
                        }
                    }
                    finally
                    {
                        lock (_operationLock)
                        {
                            var shouldUnload = _unloadAfterCurrentOperation;
                            _unloadAfterCurrentOperation = false;
                            _operationName = "";
                            if (ReferenceEquals(_operationCancellationTokenSource, cancellationTokenSource))
                            {
                                _operationCancellationTokenSource = null;
                            }

                            if (shouldUnload)
                            {
                                ClearTalkRequirement("Not loaded");
                            }
                        }

                        cancellationTokenSource.Dispose();
                    }
                },
                CancellationToken.None);

            return true;
        }
    }

    // Talk addon callbacks
    // --------------------------------
    private unsafe void TalkVisibilityHandler(AddonEvent type, AddonArgs args)
    {
        if (!_plugin.Config.TalkDialogueEnabled)
        {
            _talkAddonVisible = false;
            return;
        }

        var addon = (AtkUnitBase*)args.Addon.Address;
        var isVisible = addon != null && addon->IsVisible;
        if (_talkAddonVisible && !isVisible)
        {
            OnTalkClosed();
            return;
        }

        _talkAddonVisible = isVisible;
    }

    private void TalkCloseHandler(AddonEvent type, AddonArgs args)
    {
        if (!_talkAddonVisible) return;

        OnTalkClosed();
    }

    private void OnTalkClosed()
    {
        _talkAddonVisible = false;
        // the next talk can start with the same line again, e.g. npcs that only have one line
        ForgetTalkLine();
        if (_plugin.Config is
            {
                TalkDialogueEnabled: true,
                TalkDialogueOverlayEnabled: true,
                TalkDialogueCloseWindowAutomatically: true
            })
        {
            _plugin.DialogueTranslationWindow.IsOpen = false;
        }
    }

    private void ForgetTalkLine()
    {
        _lastSpeakerName = "";
        _lastText = "";
    }

    private unsafe void TalkDrawHandler(AddonEvent type, AddonArgs args)
    {
        if (!_plugin.Config.TalkDialogueEnabled) return;

        var addon = (AtkUnitBase*)args.Addon.Address;
        if (addon == null || !addon->IsVisible) return;
        _talkAddonVisible = true;

        var nameNode = addon->GetTextNodeById(2);
        var textNode = addon->GetTextNodeById(3);
        if (nameNode == null || textNode == null) return;

        var rawSpeakerName = DialogueText.ExtractDisplayedText(new ReadOnlySeStringSpan(nameNode->NodeText.StringPtr.Value));
        var rawText = DialogueText.ExtractDisplayedText(new ReadOnlySeStringSpan(textNode->NodeText.StringPtr.Value));
        var speakerName = DialogueText.NormaliseRenderedText(rawSpeakerName);
        var text = DialogueText.NormaliseRenderedText(rawText);
        if (string.IsNullOrWhiteSpace(text)) return;

        if (speakerName == _lastSpeakerName && text == _lastText) return;
        _lastSpeakerName = speakerName;
        _lastText = text;

        var sequence = Interlocked.Increment(ref _requestSequence);
        PublishSearchingState(speakerName, text);

        if (_plugin.Config is { TalkDialogueOverlayEnabled: true, TalkDialogueOpenWindowAutomatically: true })
        {
            _plugin.DialogueTranslationWindow.IsOpen = true;
        }

        var player = CurrentPlayer();
        _ = Task.Run(() => UpdateTranslation(sequence, speakerName, text, player));
    }

    // translation pipeline
    // --------------------------------
    private void UpdateTranslation(long sequence, string speakerName, string text, PlayerContext player)
    {
        var requirement = DialogueShardRequirement.ForTalk(
            _plugin.Config.TalkDialogueInputLanguage,
            _plugin.Config.TalkDialogueTargetLanguage);
        if (!_plugin.DialogueStoreProvider.TryGetStore(requirement, out var dialogueStore))
        {
            if (sequence != Interlocked.Read(ref _requestSequence)) return;

            PublishState(new DialogueTranslationState
            {
                Status = _plugin.DialogueStoreProvider.IsPreparing
                    ? DialogueTranslationStatus.Loading
                    : DialogueTranslationStatus.NoData,
                SpeakerName = speakerName,
                SourceText = text,
            });

            if (_plugin.Config.TalkDialogueEnabled)
            {
                SetTalkRequirement();
            }

            return;
        }

        if (sequence != Interlocked.Read(ref _requestSequence)) return;

        var inputLanguage = _plugin.Config.TalkDialogueInputLanguage.ResolveInput();
        var targetLanguage = _plugin.Config.TalkDialogueTargetLanguage;
        var match = dialogueStore.Match(text, inputLanguage, targetLanguage, player.Name);

        if (sequence != Interlocked.Read(ref _requestSequence)) return;

        if (match == null)
        {
            PublishState(new DialogueTranslationState
            {
                Status = DialogueTranslationStatus.NotFound,
                SpeakerName = speakerName,
                SourceText = text,
            });
            return;
        }

        PublishState(new DialogueTranslationState
        {
            Status = DialogueTranslationStatus.Ok,
            SpeakerName = speakerName,
            SourceText = text,
            TargetTemplate = match.TargetTemplate,
            TargetText = match.TargetTemplate.Render(player.Profile),
            MatchKind = match.MatchKind,
            IsCertain = match.IsCertain,
            Key = match.Key,
        });
        _plugin.RecordLookup(
            BttLookupKey.NpcDialogue(match.Key),
            string.IsNullOrWhiteSpace(speakerName) ? "Unnamed NPC" : speakerName);
    }

    public string BuildReport(DialogueTranslationState state)
    {
        var package = ActivePackageInfo;
        var result = state.Status == DialogueTranslationStatus.Ok
            ? $"{(state.IsCertain ? "certain" : "uncertain")} {state.MatchKind} {state.Key}"
            : "not found";
        var plugin = typeof(BilingualTooltipsPlugin).Assembly.GetName().Version;
        var build = package?.BuildNumber?.ToString() ?? "-";
        var gameVersion = package?.GameVersion ?? "-";
        var client = ClientGameTextReader.CurrentLanguage.ToPackageCode();
        var input = _plugin.Config.TalkDialogueInputLanguage.ResolveInput().ToPackageCode();
        var target = _plugin.Config.TalkDialogueTargetLanguage.ToPackageCode();
        return string.Join(
            '\n',
            "BTT dialogue report",
            $"plugin {plugin} | package build {build}, {gameVersion} | client {client} | {input} > {target}",
            $"result: {result}",
            $"speaker: {state.SpeakerName}",
            $"text: {state.SourceText.Replace('\n', ' ')}");
    }

    public void RefreshCurrentTranslationRendering()
    {
        var state = State;
        if (state.Status != DialogueTranslationStatus.Ok) return;

        PublishState(new DialogueTranslationState
        {
            Status = state.Status,
            SpeakerName = state.SpeakerName,
            SourceText = state.SourceText,
            TargetTemplate = state.TargetTemplate,
            TargetText = state.TargetTemplate.Render(CurrentPlayer().Profile),
            MatchKind = state.MatchKind,
            IsCertain = state.IsCertain,
            Key = state.Key,
        });
    }

    // read on the framework thread, matching runs in the background
    private PlayerContext CurrentPlayer() => new(
        DialogueRenderProfile.Current(_plugin.Config),
        new DialoguePlayerName(Service.PlayerState.IsLoaded ? Service.PlayerState.CharacterName : ""));

    private readonly record struct PlayerContext(DialogueRenderProfile Profile, DialoguePlayerName Name);

    private void SetTalkRequirement()
    {
        if (!_plugin.Config.TalkDialogueEnabled)
        {
            ClearTalkRequirement("Not loaded");
            return;
        }

        _plugin.DialogueStoreProvider.SetRequirement(
            DialogueStoreProvider.TalkRuntimeConsumer,
            DialogueShardRequirement.ForTalk(
                _plugin.Config.TalkDialogueInputLanguage,
                _plugin.Config.TalkDialogueTargetLanguage));
    }

    private void ClearTalkRequirement(string status)
    {
        _observedStoreGeneration = _plugin.DialogueStoreProvider.Generation;
        _plugin.DialogueStoreProvider.ClearRequirement(DialogueStoreProvider.TalkRuntimeConsumer);
        Interlocked.Increment(ref _requestSequence);
        _dataStatus = status;
        PublishIdleState();
        ForgetTalkLine();
    }

    private bool TryCreateCurrentTalkTranslationRequest(out long sequence, out string speakerName, out string text)
    {
        sequence = 0;
        speakerName = _lastSpeakerName;
        text = _lastText;

        if (!_plugin.Config.TalkDialogueEnabled
            || !_talkAddonVisible
            || string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        sequence = Interlocked.Increment(ref _requestSequence);
        return true;
    }

    // shared helpers
    // --------------------------------
    private void RequestResourcePanelOpen()
    {
        if (_disposed || !_plugin.Config.TalkDialogueEnabled) return;

        try
        {
            _plugin.ConfigWindow.OpenDialogueResources();
        }
        catch (Exception ex)
        {
            Service.Log.Debug(ex, "[DialogueHandler] Failed to open dialogue resources panel");
        }
    }

    private void CleanStalePackageStaging()
    {
        try
        {
            _packageUpdater.CleanStagingPackage();
        }
        catch (Exception ex)
        {
            Service.Log.Warning(ex, "[DialogueHandler] Failed to clean stale dialogue package staging directory");
        }
    }
}
