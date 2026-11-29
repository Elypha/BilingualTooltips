using Dalamud.Interface.GameFonts;

namespace BilingualTooltips.Modules.Fonts;

internal sealed class FontBitmap(int lineHeight, Dictionary<char, FontBitmap.Glyph> glyphs)
{
    internal sealed record Glyph(int Advance, int X, int Y, int Width, int Height, byte[] Alpha);
    internal sealed record Raster(int Width, int Height, float TextWidth, float TextHeight, byte[] Rgba);
    public const int Padding = 1;

    public static unsafe FontBitmap Capture(ImFontPtr font, ImFontAtlasPtr atlas, FdtReader nativeFont)
    {
        var textures = new (nint Pixels, int Width, int Height)[atlas.Textures.Size];
        for (var index = 0; index < textures.Length; index++)
        {
            var texture = atlas.Textures[index];
            if (texture.TexPixelsAlpha8 == null && texture.TexPixelsRGBA32 == null) continue;
            byte* pixels;
            int width, height;
            atlas.GetTexDataAsAlpha8(index, &pixels, &width, &height);
            textures[index] = ((nint)pixels, width, height);
        }
        var result = new Dictionary<char, Glyph>(font.Glyphs.Size);
        for (var i = 0; i < font.Glyphs.Size; i++)
        {
            var glyph = font.Glyphs[i];
            var (pixels, width, height) = textures[(int)glyph.TextureIndex];
            if (pixels == 0) continue;
            var left = (int)MathF.Round(glyph.U0 * width);
            var top = (int)MathF.Round(glyph.V0 * height);
            var pixelWidth = Math.Max(0, (int)MathF.Round(glyph.U1 * width) - left);
            var pixelHeight = Math.Max(0, (int)MathF.Round(glyph.V1 * height) - top);
            var alpha = new byte[pixelWidth * pixelHeight];
            for (var y = 0; y < pixelHeight; y++)
                new ReadOnlySpan<byte>((byte*)pixels + (top + y) * width + left, pixelWidth).CopyTo(alpha.AsSpan(y * pixelWidth));

            var advance = (int)MathF.Round(glyph.AdvanceX);
            var glyphX = (int)MathF.Round(glyph.X0);
            if (nativeFont.FindGlyph((int)glyph.Codepoint) is { } nativeGlyph)
            {
                // use the game font's advance so the spacing looks like native text
                glyphX += (int)MathF.Floor((nativeGlyph.AdvanceWidth - advance) / 2f);
                advance = nativeGlyph.AdvanceWidth;
                // keep narrow punctuation like 。 inside its cell
                glyphX = pixelWidth <= advance ? Math.Clamp(glyphX, 0, advance - pixelWidth) : Math.Max(-Padding, glyphX);
            }
            result[(char)glyph.Codepoint] = new Glyph(advance, glyphX,
                (int)MathF.Round(glyph.Y0 + nativeFont.FontHeader.Ascent - font.Ascent), pixelWidth, pixelHeight, alpha);
        }
        return new FontBitmap(nativeFont.FontHeader.LineHeight, result);
    }

    // ～ is fine with the game font, we put it around duty names
    public static bool NeedsCjk(string text) => text.Any(c =>
        c != '\uFF5E' && (c is >= '\u2E80' and <= '\uD7FF' or >= '\uF900' and <= '\uFAFF' or >= '\uFF00' and <= '\uFFEF'));

    public Raster Render(string text, int lineSpacing, float wrapWidth, uint colour, uint edgeColour, bool edge)
    {
        var placed = new List<(Glyph Glyph, int X, int Y)>();
        var x = 0;
        var y = 0;
        var maxX = 0;
        var maxY = lineHeight;
        var spacing = lineSpacing > 0 ? lineSpacing : lineHeight;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '\r') continue;
            if (c == '\n')
            {
                maxX = Math.Max(maxX, x);
                x = 0;
                y += spacing;
                maxY = Math.Max(maxY, y + lineHeight);
                continue;
            }
            var glyph = Find(c == '\t' ? ' ' : c);
            if (glyph == null) continue;
            var advance = glyph.Advance * (c == '\t' ? 4 : 1);

            // don't break latin words, unless a word is longer than the whole line
            var wordWidth = advance;
            if (IsWord(c) && (i == 0 || !IsWord(text[i - 1])))
            {
                for (var j = i + 1; j < text.Length && IsWord(text[j]); j++)
                    wordWidth += Find(text[j])?.Advance ?? 0;
            }
            var required = wrapWidth > 0 && wordWidth <= wrapWidth ? wordWidth : advance;
            if (wrapWidth > 0 && x > 0 && x + required > wrapWidth)
            {
                maxX = Math.Max(maxX, x);
                x = 0;
                y += spacing;
                if (char.IsWhiteSpace(c)) continue;
            }
            placed.Add((glyph, x, y));
            x += advance;
            maxX = Math.Max(maxX, Math.Max(x, x - advance + glyph.X + glyph.Width));
            maxY = Math.Max(maxY, y + Math.Max(lineHeight, glyph.Y + glyph.Height));
        }

        var textWidth = maxX;
        var textHeight = maxY;
        var width = Math.Max(1, textWidth + Padding * 2);
        var height = Math.Max(1, textHeight + Padding * 2);
        var alpha = new byte[checked(width * height)];
        foreach (var (glyph, glyphX, glyphY) in placed)
        {
            var left = glyphX + glyph.X + Padding;
            var top = glyphY + glyph.Y + Padding;
            for (var py = Math.Max(0, top); py < Math.Min(height, top + glyph.Height); py++)
            for (var px = Math.Max(0, left); px < Math.Min(width, left + glyph.Width); px++)
            {
                var value = glyph.Alpha[(py - top) * glyph.Width + px - left];
                var index = py * width + px;
                alpha[index] = (byte)(value + alpha[index] * (255 - value) / 255);
            }
        }

        var rgba = new byte[checked(alpha.Length * 4)];
        for (var py = 0; py < height; py++)
        for (var px = 0; px < width; px++)
        {
            var index = py * width + px;
            var outline = 0;
            if (edge)
            {
                for (var oy = -1; oy <= 1; oy++)
                for (var ox = -1; ox <= 1; ox++)
                {
                    var sx = px + ox;
                    var sy = py + oy;
                    if (sx >= 0 && sx < width && sy >= 0 && sy < height) outline = Math.Max(outline, alpha[sy * width + sx]);
                }
            }
            var foregroundAlpha = alpha[index] * (int)(colour >> 24) / 255;
            var backgroundAlpha = outline * (int)(edgeColour >> 24) / 255 * (255 - foregroundAlpha) / 255;
            var finalAlpha = foregroundAlpha + backgroundAlpha;
            if (finalAlpha == 0) continue;
            for (var channel = 0; channel < 3; channel++)
            {
                var foreground = (colour >> (channel * 8)) & 255;
                var background = (edgeColour >> (channel * 8)) & 255;
                rgba[index * 4 + channel] = (byte)((foreground * foregroundAlpha + background * backgroundAlpha) / finalAlpha);
            }
            rgba[index * 4 + 3] = (byte)finalAlpha;
        }
        return new Raster(width, height, textWidth, textHeight, rgba);
    }

    private Glyph? Find(char c) => glyphs.GetValueOrDefault(c) ?? glyphs.GetValueOrDefault('\uFFFD') ?? glyphs.GetValueOrDefault('?');
    private static bool IsWord(char c) => c < '\u2E80' && (char.IsLetterOrDigit(c) || c is '\'' or '-');
}
