using BilingualTooltips.Modules.Fonts;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Miosuke.GameUi;

namespace BilingualTooltips.Modules;

sealed unsafe class TooltipDetailMutation
{
    private const float DescriptionCaptureScreenYTolerance = 0.5f;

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
        _name.Release(addon, _addonContract.PluginNameTranslationNodeId, clearCache);
        if (addon == null)
        {
            _nameLayoutSnapshot = null;
            return;
        }

        if (_nameLayoutSnapshot is { } snapshot && snapshot.AddonAddress == (nint)addon)
        {
            var nameNode = addon->GetTextNodeById(_addonContract.NativeNameNodeId);
            if (nameNode != null)
                nameNode->AtkResNode.SetPositionFloat(nameNode->AtkResNode.X, snapshot.NativeNameY);
        }

        _nameLayoutSnapshot = null;
    }

    public void ReleaseDescription(AtkUnitBase* addon, bool clearCache = true)
    {
        _description.Release(addon, _addonContract.PluginDescriptionTranslationNodeId, clearCache);
        if (addon == null)
        {
            _descriptionLayoutSnapshot = null;
            return;
        }

        if (_descriptionLayoutSnapshot is { } snapshot && snapshot.AddonAddress == (nint)addon)
            RestoreDescriptionLayout(addon, snapshot);

        _descriptionLayoutSnapshot = null;

        var dividerNode = AddonNodes.FindNodeInNodeList(addon, _addonContract.PluginDescriptionTranslationDividerNodeId);
        if (dividerNode != null)
        {
            if (dividerNode->IsVisible()) dividerNode->ToggleVisibility(false);

            AddonNodes.DestroyLinkedNode(addon, dividerNode);
        }
    }

    public void ApplyName(
        AtkUnitBase* addon,
        string translation,
        ushort colourKey,
        float translationOffset,
        float nativeOffset,
        float maxLineWidth)
    {
        if (addon == null || string.IsNullOrEmpty(translation)) return;

        var nativeNameNode = addon->GetTextNodeById(_addonContract.NativeNameNodeId);
        if (nativeNameNode == null) return;

        if (_nameLayoutSnapshot == null || _nameLayoutSnapshot.AddonAddress != (nint)addon)
        {
            _nameLayoutSnapshot = new NameLayoutSnapshot((nint)addon, nativeNameNode->AtkResNode.Y);
        }

        var translationNode = _name.Create(
            addon,
            nativeNameNode,
            _addonContract.PluginNameTranslationNodeId,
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
        if (addon == null || string.IsNullOrEmpty(translation)) return;

        var descriptionNode = addon->GetTextNodeById(_addonContract.NativeDescriptionNodeId);
        if (descriptionNode == null) return;

        var dividerSourceNode = GetDescriptionDividerNode(
            descriptionNode,
            _addonContract.NativeDescriptionDividerNodeId);
        if (dividerSourceNode == null) return;

        var snapshot = CaptureDescriptionLayout(addon, descriptionNode, dividerSourceNode);
        var translationNode = _description.Create(
            addon,
            descriptionNode,
            _addonContract.PluginDescriptionTranslationNodeId,
            translation,
            colourKey,
            descriptionNode->FontSize,
            descriptionNode->LineSpacing,
            wrapWidth: descriptionNode->AtkResNode.Width);
        if (translationNode.Node == null) return;

        var dividerNode = CreateTooltipDividerNode(
            addon,
            dividerSourceNode,
            (AtkResNode*)descriptionNode,
            _addonContract.PluginDescriptionTranslationDividerNodeId,
            updateDrawNodeList: false);
        if (dividerNode == null)
        {
            _description.Release(addon, _addonContract.PluginDescriptionTranslationNodeId);
            return;
        }

        translationNode.SetPosition(descriptionNode->AtkResNode.X, snapshot.DescriptionY);

        var dividerGap = MathF.Max(0f, descriptionNode->AtkResNode.Y - (dividerSourceNode->AtkResNode.Y + GetScaledHeight((AtkResNode*)dividerSourceNode)));
        var dividerY = snapshot.DescriptionY
            + translationNode.Height
            + dividerGapBefore
            + dividerGap;
        var dividerResNode = (AtkResNode*)dividerNode;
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

    private static AtkNineGridNode* GetDescriptionDividerNode(
        AtkTextNode* descriptionNode,
        uint dividerNodeId)
    {
        if (descriptionNode == null || dividerNodeId == 0) return null;

        var descriptionResNode = (AtkResNode*)descriptionNode;
        var dividerNode = descriptionResNode->PrevSiblingNode;
        if (dividerNode == null
            || dividerNode->NodeId != dividerNodeId
            || dividerNode->Type != NodeType.NineGrid
            || dividerNode->ParentNode != descriptionResNode->ParentNode
            || dividerNode->NextSiblingNode != descriptionResNode
            || !dividerNode->IsVisible())
        {
            return null;
        }

        return (AtkNineGridNode*)dividerNode;
    }

    private static AtkNineGridNode* CreateTooltipDividerNode(
        AtkUnitBase* addon,
        AtkNineGridNode* sourceNode,
        AtkResNode* insertNode,
        uint nodeId,
        bool updateDrawNodeList = true) =>
        AddonNodes.CreateNineGridNodeFromSourceBefore(addon, sourceNode, insertNode, nodeId, updateDrawNodeList);

    private DescriptionLayoutSnapshot CaptureDescriptionLayout(
        AtkUnitBase* addon,
        AtkTextNode* descriptionNode,
        AtkNineGridNode* dividerSourceNode)
    {
        var windowHeight = addon->WindowNode == null
            ? (ushort?)null
            : addon->WindowNode->AtkResNode.Height;
        var windowBackground = GetWindowBackground(addon);
        var windowBackgroundHeight = windowBackground == null
            ? (ushort?)null
            : windowBackground->Height;
        var descriptionY = descriptionNode->AtkResNode.Y;
        var captureBoundaryScreenY = GetComputedScreenY((AtkResNode*)dividerSourceNode);
        var snapshot = new DescriptionLayoutSnapshot(
            (nint)addon,
            addon->Y,
            addon->GetScaledHeight(true),
            descriptionY,
            windowHeight,
            windowBackgroundHeight);
        var candidates = new List<nint>();
        var candidateAddresses = new HashSet<nint>();

        for (var i = 0; i < addon->UldManager.NodeListCount; i++)
        {
            var node = addon->UldManager.NodeList[i];
            if (node == null
                || ShouldSkipDescriptionCaptureNode(node, descriptionNode, dividerSourceNode)
                || IsPluginNode(node)
                || !node->IsVisible())
            {
                continue;
            }

            if (GetComputedScreenY(node) + DescriptionCaptureScreenYTolerance < captureBoundaryScreenY)
            {
                continue;
            }

            var address = (nint)node;
            candidates.Add(address);
            candidateAddresses.Add(address);
        }

        foreach (var candidate in candidates)
        {
            var node = (AtkResNode*)candidate;
            if (HasCapturedAncestor(node, candidateAddresses)) continue;

            snapshot.Nodes.Add(candidate);
        }

        return snapshot;
    }

    private static bool ShouldSkipDescriptionCaptureNode(AtkResNode* node, AtkTextNode* descriptionNode, AtkNineGridNode* dividerSourceNode) =>
        node == (AtkResNode*)dividerSourceNode || IsDescriptionInsertionContainer(node, descriptionNode);

    private static bool IsDescriptionInsertionContainer(AtkResNode* node, AtkTextNode* descriptionNode)
    {
        // Moving this container would also move the plugin-owned siblings inserted inside
        var current = descriptionNode->AtkResNode.ParentNode;
        var depth = 0;
        while (current != null && depth < 32)
        {
            if (current == node) return true;

            current = current->ParentNode;
            depth++;
        }

        return false;
    }

    private static void ApplyDescriptionLayout(AtkUnitBase* addon, DescriptionLayoutSnapshot snapshot, float shift)
    {
        if ((nint)addon != snapshot.AddonAddress) return;

        snapshot.Shift = shift;
        foreach (var address in snapshot.Nodes)
        {
            var node = (AtkResNode*)address;
            if (node == null) continue;

            node->SetPositionFloat(node->X, node->Y + shift);
        }

        snapshot.HeightDelta = (ushort)MathF.Ceiling(MathF.Max(0f, shift));
        if (snapshot.WindowHeight.HasValue && addon->WindowNode != null)
        {
            addon->WindowNode->AtkResNode.SetHeight((ushort)(addon->WindowNode->AtkResNode.Height + snapshot.HeightDelta));
        }

        var windowBackground = GetWindowBackground(addon);
        if (snapshot.WindowBackgroundHeight.HasValue && windowBackground != null)
        {
            windowBackground->SetHeight((ushort)(windowBackground->Height + snapshot.HeightDelta));
        }

        ClampAddonBottomToViewport(addon, snapshot, snapshot.HeightDelta);
        snapshot.AddonYDelta = addon->Y - snapshot.AddonY;
    }

    // thought the game relays out the whole tooltip on every refresh, but it doesn't (e.g. cooldown ticks),
    // so only undo our own offsets here, writing back saved values would count other plugins' lines twice
    private static void RestoreDescriptionLayout(AtkUnitBase* addon, DescriptionLayoutSnapshot snapshot)
    {
        foreach (var address in snapshot.Nodes)
        {
            var node = (AtkResNode*)address;
            if (node == null) continue;

            node->SetPositionFloat(node->X, node->Y - snapshot.Shift);
        }

        if (snapshot.WindowHeight.HasValue && addon->WindowNode != null)
        {
            addon->WindowNode->AtkResNode.SetHeight((ushort)(addon->WindowNode->AtkResNode.Height - snapshot.HeightDelta));
        }

        var windowBackground = GetWindowBackground(addon);
        if (snapshot.WindowBackgroundHeight.HasValue && windowBackground != null)
        {
            windowBackground->SetHeight((ushort)(windowBackground->Height - snapshot.HeightDelta));
        }

        addon->SetY((short)(addon->Y - snapshot.AddonYDelta));
    }

    private static AtkResNode* GetWindowBackground(AtkUnitBase* addon) =>
        addon->WindowNode == null || addon->WindowNode->Component == null
            ? null
            : addon->WindowNode->Component->UldManager.SearchNodeById(2);

    private bool IsPluginNode(AtkResNode* node) =>
        node->NodeId == _addonContract.PluginNameTranslationNodeId
        || node->NodeId == _addonContract.PluginDescriptionTranslationNodeId
        || node->NodeId == _addonContract.PluginDescriptionTranslationDividerNodeId;

    private static bool HasCapturedAncestor(AtkResNode* node, HashSet<nint> capturedAddresses)
    {
        var parent = node->ParentNode;
        while (parent != null)
        {
            if (capturedAddresses.Contains((nint)parent)) return true;

            parent = parent->ParentNode;
        }

        return false;
    }

    private static float GetScaledHeight(AtkResNode* node) =>
        node == null
            ? 0f
            : node->Height * MathF.Max(0f, node->ScaleY);

    private static float GetComputedScreenY(AtkResNode* node)
    {
        var screenY = 0f;
        var current = node;
        var depth = 0;
        while (current != null && depth < 32)
        {
            screenY += current->Y;
            current = current->ParentNode;
            depth++;
        }

        return screenY;
    }

    private static void ClampAddonBottomToViewport(
        AtkUnitBase* addon,
        DescriptionLayoutSnapshot snapshot,
        ushort heightDelta)
    {
        var viewportHeight = ImGui.GetIO().DisplaySize.Y;
        if (viewportHeight <= 0f) return;

        var originalBottom = snapshot.AddonY + snapshot.AddonScaledHeight;
        var currentBottom = addon->Y + addon->GetScaledHeight(true);
        if (heightDelta > 0 && currentBottom <= originalBottom + DescriptionCaptureScreenYTolerance)
        {
            var addonScale = snapshot.WindowHeight is > 0
                ? snapshot.AddonScaledHeight / snapshot.WindowHeight.Value
                : MathF.Max(0f, addon->GetScale());
            currentBottom = originalBottom + (heightDelta * MathF.Max(0f, addonScale));
        }

        var overflow = currentBottom - viewportHeight;
        if (overflow <= 0f) return;

        var adjustedY = snapshot.AddonY - (int)MathF.Ceiling(overflow);
        addon->SetY((short)Math.Clamp(adjustedY, short.MinValue, short.MaxValue));
    }

    private sealed record NameLayoutSnapshot(nint AddonAddress, float NativeNameY);

    private sealed class DescriptionLayoutSnapshot
    {
        public DescriptionLayoutSnapshot(
            nint addonAddress,
            short addonY,
            float addonScaledHeight,
            float descriptionY,
            ushort? windowHeight,
            ushort? windowBackgroundHeight)
        {
            AddonAddress = addonAddress;
            AddonY = addonY;
            AddonScaledHeight = addonScaledHeight;
            DescriptionY = descriptionY;
            WindowHeight = windowHeight;
            WindowBackgroundHeight = windowBackgroundHeight;
        }

        public nint AddonAddress { get; }
        public short AddonY { get; }
        public float AddonScaledHeight { get; }
        public float DescriptionY { get; }
        public ushort? WindowHeight { get; }
        public ushort? WindowBackgroundHeight { get; }
        public List<nint> Nodes { get; } = [];
        public float Shift { get; set; }
        public ushort HeightDelta { get; set; }
        public int AddonYDelta { get; set; }
    }
}
