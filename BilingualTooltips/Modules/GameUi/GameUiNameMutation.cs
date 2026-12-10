using BilingualTooltips.Modules.Fonts;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Miosuke.GameUi;

namespace BilingualTooltips.Modules;

sealed unsafe class GameUiNameMutation
{
    private const byte FontSize = 14;

    private readonly GameUiNameContract _contract;
    private readonly NativeTranslationSlot _name = new();
    private NameLayoutSnapshot? _nameLayoutSnapshot;

    public GameUiNameMutation(GameUiNameContract contract)
    {
        _contract = contract;
    }

    public bool FontIsCurrent => _name.FontIsCurrent;

    public bool Apply(AtkUnitBase* addon, string translation, GameUiNameAppearance appearance)
    {
        var addonAddress = (nint)addon;
        if (_nameLayoutSnapshot is { } existingSnapshot && existingSnapshot.AddonAddress != addonAddress) return false;

        var nativeNameNode = addon->GetTextNodeById(_contract.NativeNameNodeId);
        if (nativeNameNode == null) return false;

        var nativeNameY = _nameLayoutSnapshot?.NativeNameY ?? nativeNameNode->AtkResNode.Y;
        _nameLayoutSnapshot = new NameLayoutSnapshot(addonAddress, nativeNameY);

        var translationNode = _name.Create(
            addon,
            nativeNameNode,
            PluginNodeIds.NameTranslation,
            $"～ {translation} ～",
            appearance.ColourKey,
            fontSize: FontSize,
            fixedWidth: _contract.TranslationWidth ?? nativeNameNode->AtkResNode.Width,
            fixedHeight: _contract.TranslationHeight,
            alignment: _contract.TranslationAlignment ?? nativeNameNode->AlignmentType);
        if (translationNode.Node == null) return false;
        translationNode.SetPosition(nativeNameNode->AtkResNode.X, nativeNameY + appearance.TranslationOffset);
        nativeNameNode->AtkResNode.SetPositionFloat(
            nativeNameNode->AtkResNode.X,
            nativeNameY + appearance.NativeNameOffset);
        translationNode.Node->ToggleVisibility(true);
        AddonNodes.UpdateDrawNodeList(addon);
        return true;
    }

    public void Release(AtkUnitBase* addon)
    {
        _name.Release(addon);
        if (addon == null || _nameLayoutSnapshot is not { } snapshot || snapshot.AddonAddress != (nint)addon) return;

        var nativeNameNode = addon->GetTextNodeById(_contract.NativeNameNodeId);
        if (nativeNameNode != null)
            nativeNameNode->AtkResNode.SetPositionFloat(nativeNameNode->AtkResNode.X, snapshot.NativeNameY);

        _nameLayoutSnapshot = null;
    }

    private sealed record NameLayoutSnapshot(nint AddonAddress, float NativeNameY);
}
