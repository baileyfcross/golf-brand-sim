using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GolfBrandSim.Game.UI;

public sealed class UiContext
{
    public UiContext(SpriteBatch spriteBatch, PrimitiveBatch primitiveBatch, PixelFont pixelFont, Rectangle viewportBounds)
    {
        SpriteBatch = spriteBatch;
        PrimitiveBatch = primitiveBatch;
        PixelFont = pixelFont;
        ViewportBounds = viewportBounds;
    }

    public SpriteBatch SpriteBatch { get; }

    public PrimitiveBatch PrimitiveBatch { get; }

    public PixelFont PixelFont { get; }

    public Rectangle ViewportBounds { get; }

    /// <summary>The sprite batch's transform (screen shake); kept when 3D drawing pauses the batch.</summary>
    public Matrix Transform { get; init; } = Matrix.Identity;

    public void FillRectangle(Rectangle rectangle, Color color)
    {
        PrimitiveBatch.FillRectangle(SpriteBatch, rectangle, color);
    }

    public void DrawBorder(Rectangle rectangle, Color color, int thickness = 1)
    {
        PrimitiveBatch.DrawBorder(SpriteBatch, rectangle, color, thickness);
    }

    public void DrawLine(Vector2 from, Vector2 to, Color color, float thickness = 1)
    {
        PrimitiveBatch.DrawLine(SpriteBatch, from, to, color, thickness);
    }

    /// <summary>Joins the points with lines (closing the loop if asked).</summary>
    public void DrawPolyline(IReadOnlyList<Vector2> points, Color color, float thickness = 1, bool closed = false)
    {
        for (var i = 0; i + 1 < points.Count; i++)
            DrawLine(points[i], points[i + 1], color, thickness);
        if (closed && points.Count > 2)
            DrawLine(points[^1], points[0], color, thickness);
    }

    /// <summary>
    /// Draws 3D content into <paramref name="area"/>: pauses the sprite batch, points the device at that part of the
    /// screen, runs <paramref name="draw"/>, then carries on with 2D drawing.
    /// </summary>
    public void Draw3D(Rectangle area, Action<GraphicsDevice> draw)
    {
        var device = SpriteBatch.GraphicsDevice;
        var clipped = Rectangle.Intersect(area, device.Viewport.Bounds);
        if (clipped.Width <= 0 || clipped.Height <= 0)
            return;

        SpriteBatch.End();
        var saved = device.Viewport;
        try
        {
            device.Viewport = new Viewport(clipped);
            draw(device);
        }
        finally
        {
            device.Viewport = saved;
            SpriteBatch.Begin(samplerState: SamplerState.PointClamp, transformMatrix: Transform);
        }
    }

    public void DrawText(string text, Vector2 position, Color color, int scale = 2)
    {
        PixelFont.DrawString(SpriteBatch, PrimitiveBatch, text, position, color, scale);
    }

    /// <summary>Text of any size, centred on a point (scale 1 = title size).</summary>
    public void DrawTextScaled(string text, Vector2 centre, Color color, float scale, float rotation = 0)
    {
        PixelFont.DrawStringCentered(SpriteBatch, text, centre, color, scale, rotation);
    }

    public Point MeasureText(string text, int scale = 2)
    {
        return PixelFont.MeasureString(text, scale);
    }

    public void DrawCenteredText(string text, Rectangle bounds, Color color, int scale = 2)
    {
        // Step down a font size rather than spill past the edges of a button or tab.
        while (scale > 1 && MeasureText(text, scale).X > bounds.Width - 8)
            scale--;

        var size = MeasureText(text, scale);
        var x = bounds.X + (bounds.Width - size.X) / 2;
        var y = bounds.Y + (bounds.Height - size.Y) / 2;
        DrawText(text, new Vector2(x, y), color, scale);
    }

    /// <summary>Cuts text down (with "..") so it fits in maxWidth pixels at this size.</summary>
    public string FitText(string text, int maxWidth, int scale = 1)
    {
        if (MeasureText(text, scale).X <= maxWidth)
            return text;

        for (var length = text.Length - 1; length > 0; length--)
        {
            var candidate = text[..length].TrimEnd() + "..";
            if (MeasureText(candidate, scale).X <= maxWidth)
                return candidate;
        }

        return string.Empty;
    }
}