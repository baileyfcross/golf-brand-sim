using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace GolfBrandSim.Game.App;

public readonly record struct InputState(
    KeyboardState Current,
    KeyboardState Previous,
    MouseState CurrentMouse,
    MouseState PreviousMouse)
{
    public bool IsNewKeyPress(Keys key)
    {
        return Current.IsKeyDown(key) && Previous.IsKeyUp(key);
    }

    public Point MousePosition => new(CurrentMouse.X, CurrentMouse.Y);

    public bool IsNewLeftClick()
    {
        return CurrentMouse.LeftButton == ButtonState.Pressed && PreviousMouse.LeftButton == ButtonState.Released;
    }

    public bool IsLeftDown => CurrentMouse.LeftButton == ButtonState.Pressed;

    public bool IsLeftReleased => CurrentMouse.LeftButton == ButtonState.Released && PreviousMouse.LeftButton == ButtonState.Pressed;

    /// <summary>Mouse movement since last frame.</summary>
    public Point MouseDelta => new(CurrentMouse.X - PreviousMouse.X, CurrentMouse.Y - PreviousMouse.Y);

    /// <summary>Wheel notches since last frame (positive = up).</summary>
    public int WheelNotches => (CurrentMouse.ScrollWheelValue - PreviousMouse.ScrollWheelValue) / 120;
}