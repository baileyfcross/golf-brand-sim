using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GolfBrandSim.Game.UI;

public sealed class PrimitiveBatch
{
    private readonly Texture2D _pixel;

    public PrimitiveBatch(GraphicsDevice graphicsDevice)
    {
        _pixel = new Texture2D(graphicsDevice, 1, 1);
        _pixel.SetData([Color.White]);
    }

    public void FillRectangle(SpriteBatch spriteBatch, Rectangle rectangle, Color color)
    {
        spriteBatch.Draw(_pixel, rectangle, color);
    }

    /// <summary>A straight line, drawn as a stretched and rotated pixel.</summary>
    public void DrawLine(SpriteBatch spriteBatch, Vector2 from, Vector2 to, Color color, float thickness)
    {
        var delta = to - from;
        var length = delta.Length();
        if (length < 0.01f)
            return;

        spriteBatch.Draw(_pixel, from, null, color, MathF.Atan2(delta.Y, delta.X), new Vector2(0, 0.5f),
            new Vector2(length, thickness), SpriteEffects.None, 0);
    }

    public void DrawBorder(SpriteBatch spriteBatch, Rectangle rectangle, Color color, int thickness)
    {
        FillRectangle(spriteBatch, new Rectangle(rectangle.X, rectangle.Y, rectangle.Width, thickness), color);
        FillRectangle(spriteBatch, new Rectangle(rectangle.X, rectangle.Bottom - thickness, rectangle.Width, thickness), color);
        FillRectangle(spriteBatch, new Rectangle(rectangle.X, rectangle.Y, thickness, rectangle.Height), color);
        FillRectangle(spriteBatch, new Rectangle(rectangle.Right - thickness, rectangle.Y, thickness, rectangle.Height), color);
    }
}