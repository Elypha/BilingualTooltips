using BilingualTooltips.Modules.Fonts;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Miosuke.GameUi;

namespace BilingualTooltips.Modules;

sealed unsafe class TooltipDetailMutation
{
    private const float PixelTolerance = 0.5f;

    private readonly TooltipDetailAddonContract _addonContract;
    private NameLayoutSnapshot? _nameLayoutSnapshot;
    private DescriptionLayoutSnapshot? _descriptionLayoutSnapshot;
    private readonly NativeTranslationSlot _name = new();
    private readonly NativeTranslationSlot _description = new();

    public TooltipDetailMutation(TooltipDetailAddonContract addonContract)
    {
        _addonContract = addonContract;
    }

    public void Release(AtkUnitBase* addon, bool clearCache = true)
    {
        ReleaseDescription(addon, clearCache);
        ReleaseName(addon, clearCache);
    }

    public void ReleaseName(AtkUnitBase* addon, bool clearCache = true)
    {
        _name.Release(addon, clearCache);
        if (addon == null || _nameLayoutSnapshot is not { } snapshot || snapshot.AddonAddress != (nint)addon) return;

        var nameNode = addon->GetTextNodeById(_addonContract.NativeNameNodeId);
        if (nameNode != null)
            nameNode->AtkResNode.SetPositionFloat(nameNode->AtkResNode.X, snapshot.NativeNameY);

        _nameLayoutSnapshot = null;
    }

    public void ReleaseDescription(AtkUnitBase* addon, bool clearCache = true)
    {
        _description.Release(addon, clearCache);
        if (addon == null || _descriptionLayoutSnapshot is not { } snapshot || snapshot.AddonAddress != (nint)addon) return;

        RestoreDescriptionLayout(addon, snapshot);
        var divider = (AtkResNode*)snapshot.Divider;
        divider->ToggleVisibility(false);
        AddonNodes.DestroyLinkedNode(addon, divider);
        _descriptionLayoutSnapshot = null;
    }

    public void ApplyName(
        AtkUnitBase* addon,
        string translation,
        ushort colourKey,
        float translationOffset,
        float nativeOffset,
        float maxLineWidth)
    {
        if (string.IsNullOrEmpty(translation)) return;

        var nativeNameNode = addon->GetTextNodeById(_addonContract.NativeNameNodeId);
        if (nativeNameNode == null) return;

        if (_nameLayoutSnapshot == null || _nameLayoutSnapshot.AddonAddress != (nint)addon)
        {
            _nameLayoutSnapshot = new NameLayoutSnapshot((nint)addon, nativeNameNode->AtkResNode.Y);
        }

        var translationNode = _name.Create(
            addon,
            nativeNameNode,
            PluginNodeIds.NameTranslation,
            translation,
            colourKey,
            maxWidth: maxLineWidth);
        if (translationNode.Node == null) return;

        var nativeY = _nameLayoutSnapshot.NativeNameY;
        translationNode.SetPosition(nativeNameNode->AtkResNode.X, nativeY + translationOffset);
        nativeNameNode->AtkResNode.SetPositionFloat(nativeNameNode->AtkResNode.X, nativeY + nativeOffset);
        translationNode.Node->ToggleVisibility(true);
        AddonNodes.UpdateDrawNodeList(addon);
    }

    public void ApplyDescription(
        AtkUnitBase* addon,
        string translation,
        ushort colourKey,
        float dividerGapBefore,
        float dividerGapAfter)
    {
        if (string.IsNullOrEmpty(translation)) return;

        var descriptionNode = addon->GetTextNodeById(_addonContract.NativeDescriptionNodeId);
        if (descriptionNode == null) return;

        var dividerSourceNode = GetDescriptionDividerNode(descriptionNode);
        if (dividerSourceNode == null) return;

        var translationNode = _description.Create(
            addon,
            descriptionNode,
            PluginNodeIds.DescriptionTranslation,
            translation,
            colourKey,
            descriptionNode->FontSize,
            descriptionNode->LineSpacing,
            wrapWidth: descriptionNode->AtkResNode.Width);
        if (translationNode.Node == null) return;

        var dividerNode = AddonNodes.CreateNineGridNodeFromSourceBefore(
            addon,
            dividerSourceNode,
            (AtkResNode*)descriptionNode,
            PluginNodeIds.DescriptionDivider,
            updateDrawNodeList: false);
        if (dividerNode == null)
        {
            _description.Release(addon);
            return;
        }

        var dividerResNode = (AtkResNode*)dividerNode;
        var snapshot = CaptureDescriptionLayout(addon, descriptionNode, dividerSourceNode, dividerResNode);
        translationNode.SetPosition(descriptionNode->AtkResNode.X, snapshot.DescriptionY);

        var dividerGap = MathF.Max(0f, descriptionNode->AtkResNode.Y - (dividerSourceNode->AtkResNode.Y + GetScaledHeight((AtkResNode*)dividerSourceNode)));
        var dividerY = snapshot.DescriptionY
            + translationNode.Height
            + dividerGapBefore
            + dividerGap;
        dividerResNode->SetPositionFloat(dividerSourceNode->AtkResNode.X, dividerY);

        var shift = dividerY
            + GetScaledHeight(dividerResNode)
            + dividerGap
            + dividerGapAfter
            - snapshot.DescriptionY;

        _descriptionLayoutSnapshot = snapshot;
        ApplyDescriptionLayout(addon, snapshot, shift);
        translationNode.Node->ToggleVisibility(true);
        dividerResNode->ToggleVisibility(true);
        AddonNodes.UpdateDrawNodeList(addon);
    }

    // the native divider sits right before the description, absent on tooltips without one
    private AtkNineGridNode* GetDescriptionDividerNode(AtkTextNode* descriptionNode)
    {
        var descriptionResNode = (AtkResNode*)descriptionNode;
        var dividerNode = descriptionResNode->PrevSiblingNode;
        if (dividerNode == null
            || dividerNode->NodeId != _addonContract.NativeDescriptionDividerNodeId
            || dividerNode->Type != NodeType.NineGrid
            || dividerNode->ParentNode != descriptionResNode->ParentNode
            || !dividerNode->IsVisible())
        {
            return null;
        }

        return (AtkNineGridNode*)dividerNode;
    }

    private static DescriptionLayoutSnapshot CaptureDescriptionLayout(
        AtkUnitBase* addon,
        AtkTextNode* descriptionNode,
        AtkNineGridNode* dividerSourceNode,
        AtkResNode* divider)
    {
        var windowHeight = addon->WindowNode == null ? 0 : addon->WindowNode->AtkResNode.Height;
        var addonScaledHeight = addon->GetScaledHeight(true);
        var snapshot = new DescriptionLayoutSnapshot(
            (nint)addon,
            (nint)divider,
            addon->Y,
            addonScaledHeight,
            // screen pixels per unit of window height
            windowHeight > 0 ? addonScaledHeight / windowHeight : MathF.Max(0f, addon->GetScale()),
            descriptionNode->AtkResNode.Y);
        var boundaryY = GetUnscaledY((AtkResNode*)dividerSourceNode);
        var candidates = new List<nint>();
        var candidateAddresses = new HashSet<nint>();

        for (var i = 0; i < addon->UldManager.NodeListCount; i++)
        {
            var node = addon->UldManager.NodeList[i];
            if (node == null
                || node == (AtkResNode*)dividerSourceNode
                || IsDescriptionInsertionContainer(node, descriptionNode)
                || IsPluginNode(node)
                || !node->IsVisible()
                || GetUnscaledY(node) + PixelTolerance < boundaryY)
            {
                continue;
            }

            var address = (nint)node;
            candidates.Add(address);
            candidateAddresses.Add(address);
        }

        foreach (var candidate in candidates)
        {
            if (!HasCapturedAncestor((AtkResNode*)candidate, candidateAddresses)) snapshot.Nodes.Add(candidate);
        }

        return snapshot;
    }

    // moving a container of the description would also move what we insert into it
    private static bool IsDescriptionInsertionContainer(AtkResNode* node, AtkTextNode* descriptionNode)
    {
        for (var current = descriptionNode->AtkResNode.ParentNode; current != null; current = current->ParentNode)
        {
            if (current == node) return true;
        }

        return false;
    }

    private static void ApplyDescriptionLayout(AtkUnitBase* addon, DescriptionLayoutSnapshot snapshot, float shift)
    {
        snapshot.Shift = shift;
        foreach (var address in snapshot.Nodes)
        {
            var node = (AtkResNode*)address;
            node->SetPositionFloat(node->X, node->Y + shift);
        }

        snapshot.HeightDelta = (ushort)MathF.Ceiling(MathF.Max(0f, shift));
        if (addon->WindowNode != null)
        {
            addon->WindowNode->AtkResNode.SetHeight((ushort)(addon->WindowNode->AtkResNode.Height + snapshot.HeightDelta));
        }

        var windowBackground = GetWindowBackground(addon);
        if (windowBackground != null)
        {
            windowBackground->SetHeight((ushort)(windowBackground->Height + snapshot.HeightDelta));
        }

        ClampAddonBottomToViewport(addon, snapshot);
        snapshot.AddonYDelta = addon->Y - snapshot.AddonY;
    }

    // only undo our own offsets. a refresh doesn't relayout the whole tooltip (e.g. cooldown ticks),
    // so writing back saved values would count other plugins' lines twice
    private static void RestoreDescriptionLayout(AtkUnitBase* addon, DescriptionLayoutSnapshot snapshot)
    {
        foreach (var address in snapshot.Nodes)
        {
            var node = (AtkResNode*)address;
            node->SetPositionFloat(node->X, node->Y - snapshot.Shift);
        }

        if (addon->WindowNode != null)
        {
            addon->WindowNode->AtkResNode.SetHeight((ushort)(addon->WindowNode->AtkResNode.Height - snapshot.HeightDelta));
        }

        var windowBackground = GetWindowBackground(addon);
        if (windowBackground != null)
        {
            windowBackground->SetHeight((ushort)(windowBackground->Height - snapshot.HeightDelta));
        }

        addon->SetY((short)(addon->Y - snapshot.AddonYDelta));
    }

    private static AtkResNode* GetWindowBackground(AtkUnitBase* addon) =>
        addon->WindowNode == null || addon->WindowNode->Component == null
            ? null
            : addon->WindowNode->Component->UldManager.SearchNodeById(2);

    private static bool IsPluginNode(AtkResNode* node) =>
        node->NodeId is PluginNodeIds.NameTranslation or PluginNodeIds.DescriptionTranslation or PluginNodeIds.DescriptionDivider;

    private static bool HasCapturedAncestor(AtkResNode* node, HashSet<nint> capturedAddresses)
    {
        for (var parent = node->ParentNode; parent != null; parent = parent->ParentNode)
        {
            if (capturedAddresses.Contains((nint)parent)) return true;
        }

        return false;
    }

    private static float GetScaledHeight(AtkResNode* node) => node->Height * MathF.Max(0f, node->ScaleY);

    // y within the addon, scales ignored, only used to compare nodes
    private static float GetUnscaledY(AtkResNode* node)
    {
        var y = 0f;
        for (var current = node; current != null; current = current->ParentNode)
        {
            y += current->Y;
        }

        return y;
    }

    private static void ClampAddonBottomToViewport(AtkUnitBase* addon, DescriptionLayoutSnapshot snapshot)
    {
        var viewportHeight = ImGui.GetIO().DisplaySize.Y;
        if (viewportHeight <= 0f) return;

        var originalBottom = snapshot.AddonY + snapshot.AddonScaledHeight;
        var currentBottom = addon->Y + addon->GetScaledHeight(true);
        // the scaled height may not include the new height yet
        if (snapshot.HeightDelta > 0 && currentBottom <= originalBottom + PixelTolerance)
        {
            currentBottom = originalBottom + (snapshot.HeightDelta * snapshot.AddonScale);
        }

        var overflow = currentBottom - viewportHeight;
        if (overflow <= 0f) return;

        var adjustedY = snapshot.AddonY - (int)MathF.Ceiling(overflow);
        addon->SetY((short)Math.Clamp(adjustedY, short.MinValue, short.MaxValue));
    }

    private sealed record NameLayoutSnapshot(nint AddonAddress, float NativeNameY);

    private sealed class DescriptionLayoutSnapshot(
        nint addonAddress,
        nint divider,
        short addonY,
        float addonScaledHeight,
        float addonScale,
        float descriptionY)
    {
        public nint AddonAddress { get; } = addonAddress;
        public nint Divider { get; } = divider;
        public short AddonY { get; } = addonY;
        public float AddonScaledHeight { get; } = addonScaledHeight;
        public float AddonScale { get; } = addonScale;
        public float DescriptionY { get; } = descriptionY;
        public List<nint> Nodes { get; } = [];
        public float Shift { get; set; }
        public ushort HeightDelta { get; set; }
        public int AddonYDelta { get; set; }
    }
}
