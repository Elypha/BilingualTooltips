using BilingualTooltips.Modules.Fonts;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Miosuke.GameUi;

namespace BilingualTooltips.Modules;

sealed unsafe class CosmicMissionNameMutation
{
    private readonly CosmicMissionNameAddonContract _addonContract;
    private NameLayoutSnapshot? _nameLayoutSnapshot;
    private readonly NativeTranslationSlot _name = new();
    public FontBitmap? AppliedFont => _name.AppliedFont;

    public CosmicMissionNameMutation(CosmicMissionNameAddonContract addonContract)
    {
        _addonContract = addonContract;
    }

    public bool Apply(
        AtkUnitBase* addon,
        string translation,
        CosmicMissionNameAppearance appearance)
    {
        if (addon == null || string.IsNullOrWhiteSpace(translation)) return false;

        var addonAddress = (nint)addon;
        if (_nameLayoutSnapshot is { } existingSnapshot && existingSnapshot.AddonAddress != addonAddress) return false;

        var nativeNameNode = addon->GetTextNodeById(_addonContract.NativeNameNodeId);
        if (nativeNameNode == null) return false;

        var nativeNameY = _nameLayoutSnapshot?.NativeNameY ?? nativeNameNode->AtkResNode.Y;
        _nameLayoutSnapshot = new NameLayoutSnapshot(addonAddress, nativeNameY);

        var translationNode = _name.Create(
            addon,
            nativeNameNode,
            _addonContract.PluginNameTranslationNodeId,
            $"～ {translation} ～",
            appearance.ColourKey,
            fontSize: 14,
            fixedWidth: nativeNameNode->AtkResNode.Width,
            fixedHeight: _addonContract.TranslationHeight,
            alignment: nativeNameNode->AlignmentType);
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
        _name.Release(addon, _addonContract.PluginNameTranslationNodeId);
        if (addon == null)
        {
            _nameLayoutSnapshot = null;
            return;
        }

        if (_nameLayoutSnapshot is { } snapshot && snapshot.AddonAddress == (nint)addon)
        {
            var nativeNameNode = addon->GetTextNodeById(_addonContract.NativeNameNodeId);
            if (nativeNameNode != null)
            {
                nativeNameNode->AtkResNode.SetPositionFloat(nativeNameNode->AtkResNode.X, snapshot.NativeNameY);
            }

            _nameLayoutSnapshot = null;
        }
    }

    private sealed record NameLayoutSnapshot(nint AddonAddress, float NativeNameY);
}
