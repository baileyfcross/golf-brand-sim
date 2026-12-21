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
        _fonts = [small, body, title];

        // The fonts only cover ASCII 32-126; draw '?' instead of throwing on anything else.
        foreach (var font in _fonts)
            font.DefaultCharacter ??= '?';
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

    public Point MeasureString(string text, int scale)
    {
        var size = FontFor(scale).MeasureString(text);
        return new Point((int)MathF.Ceiling(size.X), (int)MathF.Ceiling(size.Y));
    }

    private SpriteFont FontFor(int scale) => _fonts[Math.Clamp(scale, 1, _fonts.Length) - 1];
}
