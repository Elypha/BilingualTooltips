using System.Buffers.Binary;
using System.IO;
using Dalamud;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.IoC;
using Dalamud.Storage.Assets;

namespace BilingualTooltips.Modules.Fonts;

internal sealed class TranslationFonts : IDisposable
{
    private const float SmallNativeFontGamma = 1.9f;
    private static readonly byte[] NativeSizes = [12, 14];
    private readonly object _buildLock = new();
    private readonly Lazy<float> _lineHeightPerEm;
    private readonly IFontHandle[] _nativeHandles;
    private readonly FontBitmap?[] _bitmaps = new FontBitmap?[NativeSizes.Length];
    private bool _disposed;
    private bool _reportedUnsupportedSize;

    [PluginService] private IDalamudAssetManager Assets { get; set; } = null!;

    public TranslationFonts()
    {
        Service.PluginInterface.Inject(this);
        _lineHeightPerEm = new Lazy<float>(() =>
        {
            using var stream = Assets.CreateStream(DalamudAsset.NotoSansCjkRegular);
            return ReadLineHeightPerEm(stream);
        });
        Body = CreateUi(20f);
        Ui = CreateUi(UiBuilder.DefaultFontSizePx);
        _nativeHandles = [.. Enumerable.Range(0, NativeSizes.Length).Select(CreateNative)];
    }

    public IFontHandle Body { get; }
    public IFontHandle Ui { get; }

    // null while the atlas is still building
    public FontBitmap? GetBitmap(byte nativeSize)
    {
        var index = Array.IndexOf(NativeSizes, nativeSize);
        if (index >= 0) return Volatile.Read(ref _bitmaps[index]);

        if (!_reportedUnsupportedSize) Service.Log.Warning($"[Fonts] No bitmap for game font size {nativeSize}, translations there use the game font");
        _reportedUnsupportedSize = true;
        return null;
    }

    private unsafe IFontHandle CreateUi(float size) =>
        Service.PluginInterface.UiBuilder.FontAtlas.NewDelegateFontHandle(toolkit => toolkit.OnPreBuild(preBuild =>
        {
            var font = AddFont(preBuild, size);
            preBuild.RegisterPostBuild(() => AddFormattingGlyph(font));
        }));

    private IFontHandle CreateNative(int index) =>
        Service.PluginInterface.UiBuilder.FontAtlas.NewDelegateFontHandle(toolkit => toolkit.OnPreBuild(preBuild =>
        {
            var nativeSize = NativeSizes[index];
            var nativeFont = new FdtReader(Service.Data.GetFile($"common/font/AXIS_{nativeSize}.fdt")!.Data);
            // SizePx is line height not em size, convert it so cjk glyphs match the game font size
            var font = AddFont(preBuild, nativeSize * _lineHeightPerEm.Value, nativeSize);
            // copy the glyphs out here, the atlas can be rebuilt or disposed anytime after this
            preBuild.RegisterPostBuild(() =>
            {
                AddFormattingGlyph(font);
                var bitmap = FontBitmap.Capture(font, preBuild.NewImAtlas, nativeFont);
                lock (_buildLock)
                {
                    if (_disposed) return;
                    Volatile.Write(ref _bitmaps[index], bitmap);
                }
            });
        }));

    private static ImFontPtr AddFont(IFontAtlasBuildToolkitPreBuild preBuild, float size, byte nativeSize = 0)
    {
        var config = new SafeFontConfig
        {
            SizePx = size,
            GlyphRanges = TranslationFontGlyphRanges.All,
        };
        // 12px looks too thin next to the game font, 14px is ok
        if (nativeSize == 12) config.RasterizerGamma = SmallNativeFontGamma;
        var font = preBuild.AddDalamudAssetFont(DalamudAsset.NotoSansCjkRegular, config);
        // the game already scales native nodes, skip dalamud's global font scale
        if (nativeSize != 0) preBuild.SetFontScaleMode(font, FontScaleMode.SkipHandling);
        preBuild.AddGameSymbol(new SafeFontConfig { SizePx = size, MergeFont = font });
        preBuild.Font = font;
        return font;
    }

    private static unsafe void AddFormattingGlyph(ImFontPtr font)
    {
        // a korean name has a RLM (U+200F) in it, don't draw a box for it
        font.AddGlyph(null, '\u200F', 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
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
        lock (_buildLock)
        {
            _disposed = true;
            Array.Clear(_bitmaps);
        }
        foreach (var handle in _nativeHandles) handle.Dispose();
        Ui.Dispose();
        Body.Dispose();
    }
}
