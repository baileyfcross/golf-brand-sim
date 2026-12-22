using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GolfBrandSim.Game.UI;

/// <summary>
/// Draws text with one of three real font sizes instead of scaling a single bitmap, so text stays sharp.
/// The integer "scale" used throughout the UI picks the size: 1 = small, 2 = body, 3 = title.
/// </summary>
public sealed class PixelFont
{
    private readonly SpriteFont[] _fonts;

    public PixelFont(SpriteFont small, SpriteFont body, SpriteFont title)
    {
        _fonts = [CenterGlyphs(small), CenterGlyphs(body), CenterGlyphs(title)];

        // The fonts only cover ASCII 32-126; draw '?' instead of throwing on anything else.
        foreach (var font in _fonts)
            font.DefaultCharacter ??= '?';
    }

    /// <summary>
    /// MonoGame's font builder drops each letter's left-side spacing and adds it to the right, so narrow letters
    /// like "I" and "1" sit hard against the letter before them with a gap after ("SK IN"). This rebuilds the font
    /// with each letter centred in its own width. Every letter keeps the same total width, so text measures the same.
    /// </summary>
    private static SpriteFont CenterGlyphs(SpriteFont font)
    {
        var glyphs = font.GetGlyphs();
        var characters = font.Characters.ToList();
        var bounds = new List<Rectangle>(characters.Count);
        var cropping = new List<Rectangle>(characters.Count);
        var kerning = new List<Vector3>(characters.Count);
        foreach (var c in characters)
        {
            var glyph = glyphs[c];
            var total = glyph.WidthIncludingBearings;
            var slack = total - glyph.BoundsInTexture.Width - glyph.Cropping.X;
            var left = glyph.LeftSideBearing;
            if (left == 0 && glyph.BoundsInTexture.Width > 1 && slack >= 2)
                left = slack / 2f;

            bounds.Add(glyph.BoundsInTexture);
            cropping.Add(glyph.Cropping);
            kerning.Add(new Vector3(left, glyph.Width, total - left - glyph.Width));
        }

        return new SpriteFont(font.Texture, bounds, cropping, characters, font.LineSpacing, font.Spacing, kerning, font.DefaultCharacter);
    }

    /// <summary>True if the font can draw this character (printable ASCII 32-126).</summary>
    public static bool IsSupported(char c) => c >= ' ' && c <= '~';

    public int LineHeight(int scale) => FontFor(scale).LineSpacing;

    public void DrawString(SpriteBatch spriteBatch, PrimitiveBatch primitiveBatch, string text, Vector2 position, Color color, int scale)
    {
        // Snap to whole pixels so glyphs are drawn 1:1 and stay crisp.
        var snapped = new Vector2(MathF.Round(position.X), MathF.Round(position.Y));
        spriteBatch.DrawString(FontFor(scale), text, snapped, color);
    }

    /// <summary>Title-size text centred on a point at any scale (for animated pops and banners).</summary>
    public void DrawStringCentered(SpriteBatch spriteBatch, string text, Vector2 centre, Color color, float scale, float rotation = 0)
    {
        var font = _fonts[^1];
        var size = font.MeasureString(text);
        spriteBatch.DrawString(font, text, centre, color, rotation, size / 2, scale, SpriteEffects.None, 0);
    }

    /// <summary>Size of title-size text drawn at this scale.</summary>
    public Vector2 MeasureScaled(string text, float scale) => _fonts[^1].MeasureString(text) * scale;

    public Point MeasureString(string text, int scale)
    {
        var size = FontFor(scale).MeasureString(text);
        return new Point((int)MathF.Ceiling(size.X), (int)MathF.Ceiling(size.Y));
    }

    private SpriteFont FontFor(int scale) => _fonts[Math.Clamp(scale, 1, _fonts.Length) - 1];
}
