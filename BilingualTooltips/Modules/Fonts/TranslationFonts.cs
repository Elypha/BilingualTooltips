using System.Buffers.Binary;
using System.IO;
using BilingualTooltips.Modules.Dialogue;
using Dalamud;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.IoC;
using Dalamud.Storage.Assets;

namespace BilingualTooltips.Modules.Fonts;

internal sealed class TranslationFonts : IDisposable
{
    private const float SmallNativeFontGamma = 1.9f;
    private readonly object _buildLock = new();
    private readonly Lazy<float> _lineHeightPerEm;
    private readonly IFontHandle _native12;
    private readonly IFontHandle _native14;
    private bool _disposed;
    private FontBitmap? _bitmap12;
    private FontBitmap? _bitmap14;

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
        _native12 = CreateNative(12);
        _native14 = CreateNative(14);
    }

    public IFontHandle Body { get; }
    public IFontHandle Ui { get; }
    public FontBitmap? GetBitmap(byte nativeSize) => nativeSize switch
    {
        12 => Volatile.Read(ref _bitmap12),
        14 => Volatile.Read(ref _bitmap14),
        _ => null,
    };

    private unsafe IFontHandle CreateUi(float size) =>
        Service.PluginInterface.UiBuilder.FontAtlas.NewDelegateFontHandle(toolkit => toolkit.OnPreBuild(preBuild =>
        {
            var font = AddFont(preBuild, size);
            preBuild.RegisterPostBuild(() => AddFormattingGlyph(font));
        }));

    private IFontHandle CreateNative(byte nativeSize) =>
        Service.PluginInterface.UiBuilder.FontAtlas.NewDelegateFontHandle(toolkit => toolkit.OnPreBuild(preBuild =>
        {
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
                    if (nativeSize == 12) Volatile.Write(ref _bitmap12, bitmap);
                    else Volatile.Write(ref _bitmap14, bitmap);
                }
            });
        }));

    private static ImFontPtr AddFont(IFontAtlasBuildToolkitPreBuild preBuild, float size, byte nativeSize = 0)
    {
        var config = new SafeFontConfig
        {
            SizePx = size,
            GlyphRanges = DialogueFontGlyphRanges.Current,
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
            Volatile.Write(ref _bitmap12, null);
            Volatile.Write(ref _bitmap14, null);
        }
        _native14.Dispose();
        _native12.Dispose();
        Ui.Dispose();
        Body.Dispose();
    }
}
