using BilingualTooltips.Modules.Lookup;
using Dalamud.Game.Addon.Lifecycle;

namespace BilingualTooltips.Modules;

public unsafe partial class ContentsFinderHandler : IDisposable
{
    private readonly BilingualTooltipsPlugin _plugin;
    private readonly GameUiNameController _journalDetail;
    private readonly GameUiNameController _contentsFinderConfirm;
    // cfpop reads it on a thread-pool task
    private volatile bool _disposed;

    public ContentsFinderHandler(BilingualTooltipsPlugin plugin)
    {
        _plugin = plugin;
        _journalDetail = new GameUiNameController(
            GameUiNameContract.JournalDetail,
            ShouldShowContentName,
            ResolveJournalDetailContent,
            GetContentNameAppearance,
            LocateParentScopedJournalDetailAddon,
            RecordContentLookup);
        _contentsFinderConfirm = new GameUiNameController(
            GameUiNameContract.ContentsFinderConfirm,
            ShouldShowContentName,
            ResolveContentsFinderConfirmContent,
            GetContentNameAppearance,
            LocateTopLevelContentsFinderConfirmAddon,
            RecordContentLookup);
    }

    public void StartHook()
    {
        Service.AddonLifecycle.RegisterListener(AddonEvent.PostRefresh, "ContentsFinder", ContentsFinderRefreshHandler);
        Service.AddonLifecycle.RegisterListener(AddonEvent.PreHide, "ContentsFinder", ContentsFinderCleanupHandler);
        Service.AddonLifecycle.RegisterListener(AddonEvent.PreFinalize, "ContentsFinder", ContentsFinderCleanupHandler);
        Service.AddonLifecycle.RegisterListener(AddonEvent.PreHide, _journalDetail.AddonName, _journalDetail.CleanupHandler);
        Service.AddonLifecycle.RegisterListener(AddonEvent.PreFinalize, _journalDetail.AddonName, _journalDetail.CleanupHandler);
        Service.AddonLifecycle.RegisterListener(AddonEvent.PostSetup, _contentsFinderConfirm.AddonName, _contentsFinderConfirm.ApplyHandler);
        Service.AddonLifecycle.RegisterListener(AddonEvent.PreHide, _contentsFinderConfirm.AddonName, ContentsFinderConfirmCleanupHandler);
        Service.AddonLifecycle.RegisterListener(AddonEvent.PreFinalize, _contentsFinderConfirm.AddonName, ContentsFinderConfirmCleanupHandler);
        Service.ClientState.CfPop += ClientStateOnCfPop;
    }

    public void Dispose()
    {
        _disposed = true;
        Service.ClientState.CfPop -= ClientStateOnCfPop;
        Service.AddonLifecycle.UnregisterListener(AddonEvent.PostRefresh, "ContentsFinder", ContentsFinderRefreshHandler);
        Service.AddonLifecycle.UnregisterListener(AddonEvent.PreHide, "ContentsFinder", ContentsFinderCleanupHandler);
        Service.AddonLifecycle.UnregisterListener(AddonEvent.PreFinalize, "ContentsFinder", ContentsFinderCleanupHandler);
        Service.AddonLifecycle.UnregisterListener(AddonEvent.PreHide, _journalDetail.AddonName, _journalDetail.CleanupHandler);
        Service.AddonLifecycle.UnregisterListener(AddonEvent.PreFinalize, _journalDetail.AddonName, _journalDetail.CleanupHandler);
        Service.AddonLifecycle.UnregisterListener(AddonEvent.PostSetup, _contentsFinderConfirm.AddonName, _contentsFinderConfirm.ApplyHandler);
        Service.AddonLifecycle.UnregisterListener(AddonEvent.PreHide, _contentsFinderConfirm.AddonName, ContentsFinderConfirmCleanupHandler);
        Service.AddonLifecycle.UnregisterListener(AddonEvent.PreFinalize, _contentsFinderConfirm.AddonName, ContentsFinderConfirmCleanupHandler);
        ReleaseAllCurrent();
        ClearContentsFinderConfirmIdentity();
    }

    public void ReleaseAllCurrent()
    {
        _journalDetail.ReleaseCurrent();
        _contentsFinderConfirm.ReleaseCurrent();
    }

    private bool ShouldShowContentName() =>
        _plugin.Config.GameUiNameLanguage != BttLanguage.Off;

    private GameUiNameAppearance GetContentNameAppearance() =>
        new(
            ColourKey: (ushort)_plugin.Config.GameUiNameColourKey,
            TranslationOffset: _plugin.Config.OffsetGameUiNameTranslation,
            NativeNameOffset: _plugin.Config.OffsetGameUiNameNative);

    private GameUiNameContent? ResolveContentName(GameTextResolver.ContentReference reference, string displayName)
    {
        return GameTextResolver.TryGetContentName(reference, _plugin.Config.GameUiNameLanguage, out var translation)
            ? new GameUiNameContent(BttLookupKey.Content(reference), displayName, FormatContentNameTranslation(translation))
            : null;
    }

    private static string ResolveCurrentClientContentName(GameTextResolver.ContentReference reference) =>
        GameTextResolver.TryGetCurrentClientContentName(reference, out var displayName)
            ? displayName
            : BttLookupDisplay.DisplayId(BttLookupKey.Content(reference));

    private void RecordContentLookup(GameUiNameContent content) => _plugin.RecordLookup(content.Key, content.DisplayName);

    // english and french names start with a lowercase article, as a title it's capitalised
    private static string FormatContentNameTranslation(string translation) =>
        char.IsLower(translation[0])
            ? char.ToUpperInvariant(translation[0]) + translation[1..]
            : translation;
}
