using BilingualTooltips.Modules.Lookup;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace BilingualTooltips.Modules;

sealed unsafe class GameUiNameController
{
    private readonly GameUiNameContract _contract;
    private readonly GameUiNameMutation _mutation;
    private readonly Func<bool> _shouldShowTranslation;
    private readonly Func<GameUiNameContent?> _resolveContent;
    private readonly Func<GameUiNameAppearance> _getAppearance;
    private readonly AddonLocator _locateAddon;
    private readonly Action<GameUiNameContent> _onApplied;
    private AppliedState? _appliedState;

    public GameUiNameController(
        GameUiNameContract contract,
        Func<bool> shouldShowTranslation,
        Func<GameUiNameContent?> resolveContent,
        Func<GameUiNameAppearance> getAppearance,
        AddonLocator locateAddon,
        Action<GameUiNameContent> onApplied)
    {
        _contract = contract;
        _mutation = new GameUiNameMutation(contract);
        _shouldShowTranslation = shouldShowTranslation;
        _resolveContent = resolveContent;
        _getAppearance = getAppearance;
        _locateAddon = locateAddon;
        _onApplied = onApplied;
    }

    public string AddonName => _contract.AddonName;

    public void ApplyCurrent() => Apply(_locateAddon());
    public void ApplyHandler(AddonEvent type, AddonArgs args) => Apply((AtkUnitBase*)args.Addon.Address);
    public void CleanupHandler(AddonEvent type, AddonArgs args) => Release((AtkUnitBase*)args.Addon.Address);
    public void ReleaseCurrent() => Release(_locateAddon());

    private void Apply(AtkUnitBase* addon)
    {
        if (addon == null || !addon->IsVisible || !_shouldShowTranslation() || _resolveContent() is not { } content)
        {
            Release(addon);
            return;
        }

        var addonAddress = (nint)addon;
        if (_appliedState is { } state
            && state.AddonAddress == addonAddress
            && state.Key == content.Key
            && state.Translation == content.Translation
            && _mutation.FontIsCurrent)
        {
            return;
        }

        Release(addon);
        if (!_mutation.Apply(addon, content.Translation, _getAppearance())) return;

        _appliedState = new AppliedState(addonAddress, content.Key, content.Translation);
        _onApplied(content);
    }

    private void Release(AtkUnitBase* addon)
    {
        _mutation.Release(addon);
        if (_appliedState?.AddonAddress == (nint)addon) _appliedState = null;
    }

    private sealed record AppliedState(nint AddonAddress, BttLookupKey Key, string Translation);

    public delegate AtkUnitBase* AddonLocator();
}

readonly record struct GameUiNameContent(BttLookupKey Key, string DisplayName, string Translation);

readonly record struct GameUiNameAppearance(ushort ColourKey, float TranslationOffset, float NativeNameOffset);
