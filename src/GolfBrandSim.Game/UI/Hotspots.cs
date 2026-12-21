using GolfBrandSim.Game.App;
using Microsoft.Xna.Framework;

namespace GolfBrandSim.Game.UI;

/// <summary>
/// Clickable, draggable and scrollable regions registered while a screen draws, and handled on the next update.
/// Keeps a screen's layout in one place (its Draw) instead of repeating it in HandleInput. Regions registered later
/// are on top and win.
/// </summary>
public sealed class Hotspots
{
    private readonly List<(Rectangle Area, Action Click)> _clicks = [];
    private readonly List<(Rectangle Area, Action<Point> Drag, Action? Release)> _drags = [];
    private readonly List<(Rectangle Area, Action<int> Scroll)> _scrolls = [];
    private (Action<Point> Drag, Action? Release)? _active;

    public Point Mouse { get; private set; } = new(-1, -1);

    /// <summary>Mouse movement in the latest update (for dragging things like a 3D view).</summary>
    public Point MouseDelta { get; private set; }

    public bool IsDragging => _active is not null;

    /// <summary>Call at the start of Draw: the regions are registered again as the screen draws.</summary>
    public void Clear()
    {
        _clicks.Clear();
        _drags.Clear();
        _scrolls.Clear();
    }

    public void Click(Rectangle area, Action click) => _clicks.Add((area, click));

    /// <summary>Pressing in <paramref name="area"/> starts a drag; <paramref name="drag"/> gets the mouse each frame until release.</summary>
    public void Drag(Rectangle area, Action<Point> drag, Action? release = null) => _drags.Add((area, drag, release));

    public void Scroll(Rectangle area, Action<int> scroll) => _scrolls.Add((area, scroll));

    public bool IsHovered(Rectangle area) => !IsDragging && area.Contains(Mouse);

    public void Handle(InputState input)
    {
        Mouse = input.MousePosition;
        MouseDelta = input.MouseDelta;

        if (_active is { } active)
        {
            if (input.IsLeftDown)
            {
                active.Drag(Mouse);
            }
            else
            {
                _active = null;
                active.Release?.Invoke();
            }

            return;
        }

        var notches = input.WheelNotches;
        if (notches != 0)
        {
            for (var i = _scrolls.Count - 1; i >= 0; i--)
            {
                if (!_scrolls[i].Area.Contains(Mouse)) continue;
                _scrolls[i].Scroll(notches);
                break;
            }
        }

        if (!input.IsNewLeftClick())
            return;

        for (var i = _drags.Count - 1; i >= 0; i--)
        {
            if (!_drags[i].Area.Contains(Mouse)) continue;
            _active = (_drags[i].Drag, _drags[i].Release);
            _drags[i].Drag(Mouse);
            return;
        }

        for (var i = _clicks.Count - 1; i >= 0; i--)
        {
            if (!_clicks[i].Area.Contains(Mouse)) continue;
            _clicks[i].Click();
            return;
        }
    }
}
