using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GolfBrandSim.Game.UI;

public sealed class PixelFont
{
    private readonly SpriteFont _font;

    public PixelFont(SpriteFont font)
    {
        _font = font;

        // Roboto.spritefont only covers ASCII 32-126; draw '?' instead of throwing on anything else.
        _font.DefaultCharacter ??= '?';
    }

    /// <summary>True if the font can draw this character (printable ASCII 32-126).</summary>
    public static bool IsSupported(char c) => c >= ' ' && c <= '~';

    public void DrawString(SpriteBatch spriteBatch, PrimitiveBatch primitiveBatch, string text, Vector2 position, Color color, int scale)
    {
        spriteBatch.DrawString(_font, text, position, color, 0f, Vector2.Zero, (float)scale, SpriteEffects.None, 0f);
    }

    public Point MeasureString(string text, int scale)
    {
        var size = _font.MeasureString(text) * scale;
        return new Point((int)size.X, (int)size.Y);
    }
}