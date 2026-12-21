using GolfBrandSim.Game.App;
using Microsoft.Xna.Framework;

namespace GolfBrandSim.Game.UI;

/// <summary>
/// Mouse-wheel scrolling for a UiToolkit table. A screen keeps one per table: Draw passes the full row list
/// through <see cref="Window"/> to get the rows that fit, and HandleInput calls <see cref="HandleWheel"/>.
/// </summary>
public sealed class TableScroller
{
    /// <summary>Space to leave under a scrolling table for the "1-20 OF 120" hint.</summary>
    public const int HintHeight = 22;

    private const int RowsPerNotch = 3;

    private int _totalRows;

    public int Offset { get; private set; }

    public static int VisibleRows(Rectangle tableBounds) =>
        Math.Max(1, (tableBounds.Height - UiToolkit.TableHeaderHeight) / UiToolkit.TableRowHeight);

    public void HandleWheel(InputState input, Rectangle tableBounds)
    {
        var wheel = input.CurrentMouse.ScrollWheelValue - input.PreviousMouse.ScrollWheelValue;
        if (wheel != 0 && tableBounds.Contains(input.MousePosition))
            Offset = Clamp(Offset - Math.Sign(wheel) * RowsPerNotch, tableBounds);
    }

    public void Reset() => Offset = 0;

    /// <summary>Scrolls the least distance needed to bring this row into view.</summary>
    public void BringIntoView(int rowIndex, Rectangle tableBounds)
    {
        var visible = VisibleRows(tableBounds);
        if (rowIndex < Offset)
            Offset = rowIndex;
        else if (rowIndex >= Offset + visible)
            Offset = rowIndex - visible + 1;
        Offset = Clamp(Offset, tableBounds);
    }

    /// <summary>Returns the rows that fit in the table at the current scroll position.</summary>
    public string[][] Window(IReadOnlyList<string[]> rows, Rectangle tableBounds)
    {
        _totalRows = rows.Count;
        Offset = Clamp(Offset, tableBounds);
        return rows.Skip(Offset).Take(VisibleRows(tableBounds)).ToArray();
    }

    /// <summary>Draws "1-20 OF 120 (SCROLL FOR MORE)" under the table when not every row fits.</summary>
    public void DrawHint(UiContext ui, Rectangle tableBounds)
    {
        var visible = VisibleRows(tableBounds);
        if (_totalRows <= visible)
            return;

        var last = Math.Min(_totalRows, Offset + visible);
        var hint = last >= _totalRows ? "(END OF LIST)" : "(SCROLL FOR MORE)";
        ui.DrawText($"{Offset + 1}-{last} OF {_totalRows}  {hint}", new Vector2(tableBounds.X + 4, tableBounds.Bottom + 4), Theme.TextMuted, 1);
    }

    private int Clamp(int offset, Rectangle tableBounds) =>
        Math.Clamp(offset, 0, Math.Max(0, _totalRows - VisibleRows(tableBounds)));
}
