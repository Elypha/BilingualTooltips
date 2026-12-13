using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Interface.Textures;
using FFXIVClientStructs.FFXIV.Client.Graphics.Kernel;
using FFXIVClientStructs.FFXIV.Client.System.Memory;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Miosuke.GameUi;

namespace BilingualTooltips.Modules.Fonts;

internal sealed unsafe class NativeTranslationSlot
{
    private AtkUnitBase* _addon;
    private AtkResNode* _node;
    private byte _fontSize;
    private Texture* _texture;
    private AtkUldPartsList* _parts;
    private AtkUldPart* _part;
    private AtkUldAsset* _asset;
    private CacheKey? _key;
    private float _width;
    private float _height;
    private int _textureWidth;
    private int _textureHeight;
    private bool _reportedTextureError;
    private FontBitmap? _appliedFont;

    public bool FontIsCurrent => _appliedFont == BilingualTooltipsPlugin.P.TranslationFonts.GetBitmap(_fontSize);

    // a slot holds one node, callers release the previous one first
    public NativeTranslationNode Create(AtkUnitBase* addon, AtkTextNode* source, uint nodeId, string text, ushort colourKey,
        byte fontSize = 12, byte lineSpacing = 18, float wrapWidth = 0, float maxWidth = 0,
        ushort fixedWidth = 0, ushort fixedHeight = 0, AlignmentType alignment = AlignmentType.TopLeft)
    {
        _fontSize = fontSize;
        _appliedFont = BilingualTooltipsPlugin.P.TranslationFonts.GetBitmap(fontSize);
        var needsCjk = FontBitmap.NeedsCjk(text);
        if (!needsCjk) ClearCache();
        if (needsCjk && _appliedFont is { } bitmap)
        {
            var colour = ResolveColour(source, colourKey);
            var key = new CacheKey(bitmap, text, fontSize, lineSpacing, wrapWidth, colour, source->EdgeColor.RGBA, source->TextFlags.HasFlag(TextFlags.Edge));
            try
            {
                if (_key != key)
                {
                    var raster = bitmap.Render(text, lineSpacing, wrapWidth, colour, key.EdgeColour, key.Edge);
                    using var wrap = Service.Texture.CreateFromRaw(RawImageSpecification.Rgba32(raster.Width, raster.Height), raster.Rgba, "BTT translated text");
                    var texture = (Texture*)Service.Texture.ConvertToKernelTexture(wrap, leaveWrapOpen: true);
                    ClearCache();
                    _texture = texture;
                    _key = key;
                    _width = raster.TextWidth;
                    _height = raster.TextHeight;
                    _textureWidth = raster.Width;
                    _textureHeight = raster.Height;
                }
                var image = CreateImage(addon, source, nodeId);
                if (image != null)
                {
                    _addon = addon;
                    _node = (AtkResNode*)image;
                    var scaleY = 1f / bitmap.Scale;
                    var scaleX = maxWidth > 0 && _width > maxWidth ? scaleY * maxWidth / _width : scaleY;
                    image->AtkResNode.SetScale(scaleX, scaleY);
                    var alignX = (int)alignment % 3;
                    var alignY = (int)alignment / 3;
                    var offsetX = fixedWidth > 0 ? (fixedWidth - _width) * alignX / 2f : 0;
                    var offsetY = fixedHeight > 0 ? (fixedHeight - _height) * alignY / 2f : 0;
                    return new NativeTranslationNode((AtkResNode*)image,
                        offsetX - FontBitmap.Padding * scaleX, offsetY - FontBitmap.Padding * scaleY, _height, bitmap.Scale);
                }
            }
            catch (Exception ex)
            {
                if (!_reportedTextureError) Service.Log.Warning(ex, "[Fonts] Failed to create text texture, falling back to the game font");
                _reportedTextureError = true;
            }
        }

        // game font, also used while the atlas is still building
        var native = AddonNodes.CreateTextNodeFromSourceBefore(addon, source, (AtkResNode*)source, nodeId, lineSpacing, fontSize, updateDrawNodeList: false);
        if (native == null) return default;
        _addon = addon;
        _node = (AtkResNode*)native;
        native->AlignmentType = alignment;
        native->SetWidth(wrapWidth > 0 ? (ushort)wrapWidth : (ushort)1024);
        var coloured = new SeString(new UIForegroundPayload(colourKey), new TextPayload(text), new UIForegroundPayload(0));
        native->SetText(coloured.Encode());
        native->ResizeNodeForCurrentText();
        if (wrapWidth > 0) native->SetWidth((ushort)wrapWidth);
        if (maxWidth > 0 && native->AtkResNode.Width > maxWidth)
        {
            native->AtkResNode.SetScaleX(maxWidth / native->AtkResNode.Width);
            native->SetWidth((ushort)maxWidth);
        }
        if (fixedWidth > 0) native->SetWidth(fixedWidth);
        if (fixedHeight > 0) native->SetHeight(fixedHeight);
        return new NativeTranslationNode((AtkResNode*)native, 0, 0, native->AtkResNode.Height);
    }

    // other instances of the same addon don't have our node
    public void Release(AtkUnitBase* addon, bool clearCache = true)
    {
        if (_node != null)
        {
            if (addon != _addon) return;
            _node->ToggleVisibility(false);
            if (_node->Type == NodeType.Image) ((AtkImageNode*)_node)->PartsList = null;
            AddonNodes.DestroyLinkedNode(addon, _node);
            _node = null;
            _addon = null;
        }
        FreeImageParts();
        if (clearCache) ClearCache();
        _appliedFont = null;
    }

    private AtkImageNode* CreateImage(AtkUnitBase* addon, AtkTextNode* source, uint nodeId)
    {
        var node = IMemorySpace.GetUISpace()->Create<AtkImageNode>();
        if (node == null) return null;
        _parts = Allocate<AtkUldPartsList>();
        _part = Allocate<AtkUldPart>();
        _asset = Allocate<AtkUldAsset>();
        if (_parts == null || _part == null || _asset == null)
        {
            FreeImageParts();
            node->AtkResNode.Destroy(true);
            return null;
        }
        _asset->AtkTexture.Ctor();
        _texture->IncRef(); // AtkTexture holds its own ref
        _asset->AtkTexture.KernelTexture = _texture;
        _asset->AtkTexture.TextureType = TextureType.KernelTexture;
        _parts->PartCount = 1;
        _parts->Parts = _part;
        _part->Width = (ushort)_textureWidth;
        _part->Height = (ushort)_textureHeight;
        _part->UldAsset = _asset;
        node->PartsList = _parts;
        node->PartId = 0;
        // 2 = stretch, 1 crops the texture to the node size
        node->WrapMode = 2;
        node->Flags = 0;
        node->AtkResNode.Type = NodeType.Image;
        node->AtkResNode.NodeId = nodeId;
        node->AtkResNode.NodeFlags = NodeFlags.AnchorLeft | NodeFlags.AnchorTop;
        node->AtkResNode.Color = source->AtkResNode.Color;
        node->AtkResNode.SetWidth((ushort)_textureWidth);
        node->AtkResNode.SetHeight((ushort)_textureHeight);
        node->AtkResNode.ToggleVisibility(false);
        if (AddonNodes.TryLinkNodeBefore(addon, (AtkResNode*)node, (AtkResNode*)source, updateDrawNodeList: false)) return node;

        node->PartsList = null;
        node->AtkResNode.Destroy(true);
        FreeImageParts();
        return null;
    }

    private void FreeImageParts()
    {
        if (_asset != null)
        {
            if (_asset->AtkTexture.KernelTexture != null) _asset->AtkTexture.ReleaseTexture();
            IMemorySpace.Free(_asset, (ulong)sizeof(AtkUldAsset));
            _asset = null;
        }
        if (_part != null)
        {
            IMemorySpace.Free(_part, (ulong)sizeof(AtkUldPart));
            _part = null;
        }
        if (_parts != null)
        {
            IMemorySpace.Free(_parts, (ulong)sizeof(AtkUldPartsList));
            _parts = null;
        }
    }

    private void ClearCache()
    {
        if (_texture != null) _texture->DecRef();
        _texture = null;
        _key = null;
    }

    private static T* Allocate<T>() where T : unmanaged
    {
        var memory = (T*)IMemorySpace.GetUISpace()->Malloc((ulong)sizeof(T), 8);
        if (memory != null) *memory = default;
        return memory;
    }

    private static uint ResolveColour(AtkTextNode* source, ushort colourKey)
    {
        var stage = AtkStage.Instance();
        if (colourKey == 0 || stage == null || stage->AtkUIColorHolder == null) return source->TextColor.RGBA;
        // same as UIForeground: rgb from the colour key, alpha from the node
        return (stage->AtkUIColorHolder->GetColor(true, colourKey) & 0x00FFFFFF) | (source->TextColor.RGBA & 0xFF000000);
    }

    private sealed record CacheKey(FontBitmap Font, string Text, byte FontSize, byte LineSpacing, float WrapWidth, uint Colour, uint EdgeColour, bool Edge);
}

internal readonly unsafe struct NativeTranslationNode(AtkResNode* node, float offsetX, float offsetY, float height, float scale = 1f)
{
    public AtkResNode* Node => node;
    public float Height => height;

    public void SetPosition(float x, float y)
    {
        x += offsetX;
        y += offsetY;
        if (node->Type == NodeType.Image)
        {
            // ScreenX/Y can still be from the previous layout
            var parentX = 0f;
            var parentY = 0f;
            if (scale != 1f)
            {
                for (var parent = node->ParentNode; parent != null && parent->ParentNode != null; parent = parent->ParentNode)
                {
                    parentX += parent->X;
                    parentY += parent->Y;
                }
            }
            x = MathF.Ceiling((x + parentX) * scale) / scale - parentX;
            y = MathF.Round((y + parentY) * scale) / scale - parentY;
        }
        node->SetPositionFloat(x, y);
    }
}
