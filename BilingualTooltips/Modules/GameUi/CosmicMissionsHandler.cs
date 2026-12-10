using BilingualTooltips.Modules.Lookup;
using Dalamud.Game.Addon.Lifecycle;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace BilingualTooltips.Modules;

public unsafe class CosmicMissionsHandler : IDisposable
{
    private readonly BilingualTooltipsPlugin _plugin;
    private readonly GameUiNameController _mission;

    public CosmicMissionsHandler(BilingualTooltipsPlugin plugin)
    {
        _plugin = plugin;
        _mission = new GameUiNameController(
            GameUiNameContract.CosmicMission,
            ShouldShowCosmicMissionName,
            ResolveSelectedMissionContent,
            GetCosmicMissionNameAppearance,
            LocateTopLevelMissionAddon,
            content => _plugin.RecordLookup(content.Key, content.DisplayName));
    }

    public void StartHook()
    {
        Service.AddonLifecycle.RegisterListener(AddonEvent.PostSetup, _mission.AddonName, _mission.ApplyHandler);
        Service.AddonLifecycle.RegisterListener(AddonEvent.PostRefresh, _mission.AddonName, _mission.ApplyHandler);
        Service.AddonLifecycle.RegisterListener(AddonEvent.PreHide, _mission.AddonName, _mission.CleanupHandler);
        Service.AddonLifecycle.RegisterListener(AddonEvent.PreFinalize, _mission.AddonName, _mission.CleanupHandler);
    }

    public void Dispose()
    {
        Service.AddonLifecycle.UnregisterListener(AddonEvent.PostSetup, _mission.AddonName, _mission.ApplyHandler);
        Service.AddonLifecycle.UnregisterListener(AddonEvent.PostRefresh, _mission.AddonName, _mission.ApplyHandler);
        Service.AddonLifecycle.UnregisterListener(AddonEvent.PreHide, _mission.AddonName, _mission.CleanupHandler);
        Service.AddonLifecycle.UnregisterListener(AddonEvent.PreFinalize, _mission.AddonName, _mission.CleanupHandler);
        ReleaseAllCurrent();
    }

    public void ReleaseAllCurrent() => _mission.ReleaseCurrent();

    private bool ShouldShowCosmicMissionName() =>
        _plugin.Config.CosmicMissionNameLanguage != BttLanguage.Off;

    private GameUiNameAppearance GetCosmicMissionNameAppearance() =>
        new(
            ColourKey: (ushort)_plugin.Config.CosmicMissionNameColourKey,
            TranslationOffset: _plugin.Config.OffsetCosmicMissionNameTranslation,
            NativeNameOffset: _plugin.Config.OffsetCosmicMissionNameNative);

    private GameUiNameContent? ResolveSelectedMissionContent()
    {
        var agent = AgentWKSMission.Instance();
        if (agent == null || agent->Data == null) return null;

        var missionUnitId = agent->Data->SelectedMissionUnitId;
        if (!GameTextResolver.TryGetCosmicMissionReference(missionUnitId, out var reference)
            || !GameTextResolver.TryGetContentName(reference, _plugin.Config.CosmicMissionNameLanguage, out var translation))
            return null;

        translation = CleanMissionName(translation);
        if (translation.Length == 0) return null;

        var displayName = ResolveDisplayName(reference, agent->Data->SelectedMissionTitle.ToString());
        return new GameUiNameContent(BttLookupKey.Content(reference), displayName, translation);
    }

    private static string ResolveDisplayName(GameTextResolver.ContentReference reference, string windowTitle)
    {
        var name = CleanMissionName(GameTextResolver.TryGetCurrentClientContentName(reference, out var clientName) ? clientName : windowTitle);
        return name.Length > 0 ? name : BttLookupDisplay.DisplayId(BttLookupKey.Content(reference));
    }

    // some titles start with icon glyphs
    private static string CleanMissionName(string text)
    {
        var start = 0;
        while (start < text.Length && (text[start] is >= '' and <= '' || char.IsWhiteSpace(text[start])))
            start++;

        return text[start..].TrimEnd();
    }

    private static AtkUnitBase* LocateTopLevelMissionAddon() =>
        (AtkUnitBase*)Service.GameGui.GetAddonByName(GameUiNameContract.CosmicMission.AddonName).Address;
}
