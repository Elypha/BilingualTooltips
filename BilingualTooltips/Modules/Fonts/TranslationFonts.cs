using System.Buffers.Binary;
using System.IO;
using Dalamud;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.IoC;
using Dalamud.Storage.Assets;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Miosuke.UiHelper;

namespace BilingualTooltips.Modules.Fonts;

internal sealed class TranslationFonts : IDisposable
{
    private const float SmallNativeFontGamma = 1.9f;
    private readonly Task<(FontBitmap? Tooltip, FontBitmap? Name)> _bitmaps;
    private bool _reportedUnsupportedSize;

    [PluginService] private IDalamudAssetManager Assets { get; set; } = null!;

    public TranslationFonts(int tooltipRenderingScale)
    {
        Service.PluginInterface.Inject(this);
        Body = CreateUi(20f);
        Ui = CreateUi(UiBuilder.DefaultFontSizePx, withIcons: true);

        var globalScale = AtkUnitBase.GetGlobalUIScale();
        if (globalScale <= 0) globalScale = 1f;
        var tooltipScale = tooltipRenderingScale is >= 60 and <= 300 ? tooltipRenderingScale / 100f : globalScale;
        _bitmaps = BuildBitmaps(tooltipScale, globalScale);
    }

    public IFontHandle Body { get; }
    public IFontHandle Ui { get; }

    // null while the atlas is still building
    public FontBitmap? GetBitmap(byte nativeSize)
    {
        if (!_bitmaps.IsCompletedSuccessfully) return null;
        if (nativeSize == 12) return _bitmaps.Result.Tooltip;
        if (nativeSize == 14) return _bitmaps.Result.Name;

        if (!_reportedUnsupportedSize) Service.Log.Warning($"[Fonts] No bitmap for game font size {nativeSize}, translations there use the game font");
        _reportedUnsupportedSize = true;
        return null;
    }

    private static IFontHandle CreateUi(float size, bool withIcons = false) =>
        Miosuke.UiHelper.Fonts.CreateNotoSansCjk(size, icons: withIcons ? HelpWindow.RequiredIcons : default);

    private async Task<(FontBitmap? Tooltip, FontBitmap? Name)> BuildBitmaps(float tooltipScale, float globalScale)
    {
        FontBitmap? tooltip = null, name = null;
        try
        {
            using var atlas = Service.PluginInterface.UiBuilder.CreateFontAtlas(FontAtlasAutoRebuildMode.Disable, isGlobalScaled: false);
            atlas.BuildStepChange += toolkit => toolkit.OnPreBuild(preBuild =>
            {
                using var stream = Assets.CreateStream(DalamudAsset.NotoSansCjkRegular);
                var lineHeightPerEm = ReadLineHeightPerEm(stream);
                AddNativeFont(preBuild, 12, tooltipScale, lineHeightPerEm, bitmap => tooltip = bitmap);
                AddNativeFont(preBuild, 14, globalScale, lineHeightPerEm, bitmap => name = bitmap);
            });
            await atlas.BuildFontsAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Service.Log.Warning(ex, "[Fonts] Failed to build font bitmaps, falling back to the game font");
        }
        return (tooltip, name);
    }

    private static void AddNativeFont(IFontAtlasBuildToolkitPreBuild preBuild, byte size, float scale, float lineHeightPerEm, Action<FontBitmap> capture)
    {
        var nativeFont = new FdtReader(Service.Data.GetFile($"common/font/AXIS_{size}.fdt")!.Data);
        // 12px looks too thin next to the game font, 14px is ok
        var gamma = size == 12 ? SmallNativeFontGamma : (float?)null;
        var font = Miosuke.UiHelper.Fonts.AddNotoSansCjk(preBuild, size * lineHeightPerEm * scale, pixelSnapH: scale == 1f, rasterizerGamma: gamma);
        preBuild.RegisterPostBuild(() => capture(FontBitmap.Capture(font, preBuild.NewImAtlas, nativeFont, scale)));
    }

    internal static float ReadLineHeightPerEm(Stream stream)
    {
        Span<byte> header = stackalloc byte[16];
        stream.ReadExactly(header);
        var faceOffset = BinaryPrimitives.ReadUInt32BigEndian(header) == 0x74746366 // ttcf
            ? BinaryPrimitives.ReadUInt32BigEndian(header[12..])
            : 0;
        stream.Position = faceOffset;
        stream.ReadExactly(header[..12]);
        var tableCount = BinaryPrimitives.ReadUInt16BigEndian(header[4..]);
        uint head = 0, hhea = 0;
        for (var i = 0; i < tableCount; i++)
        {
            stream.ReadExactly(header);
            var tag = BinaryPrimitives.ReadUInt32BigEndian(header);
            var offset = BinaryPrimitives.ReadUInt32BigEndian(header[8..]);
            if (tag == 0x68656164) head = offset; // head
            if (tag == 0x68686561) hhea = offset; // hhea
        }
        if (head == 0 || hhea == 0) throw new InvalidDataException("The CJK font has no em metrics.");
        stream.Position = head + 18;
        stream.ReadExactly(header[..2]);
        var unitsPerEm = BinaryPrimitives.ReadUInt16BigEndian(header);
        stream.Position = hhea + 4;
        stream.ReadExactly(header[..4]);
        var ascent = BinaryPrimitives.ReadInt16BigEndian(header);
        var descent = BinaryPrimitives.ReadInt16BigEndian(header[2..]);
        if (unitsPerEm == 0 || ascent <= descent) throw new InvalidDataException("The CJK font has invalid em metrics.");
        return (float)(ascent - descent) / unitsPerEm;
    }

    public void Dispose()
    {
        Ui.Dispose();
        Body.Dispose();
    }
}
