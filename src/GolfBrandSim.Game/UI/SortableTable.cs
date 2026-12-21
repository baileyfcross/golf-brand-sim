using System.Globalization;
using System.Text.RegularExpressions;
using GolfBrandSim.Game.App;
using Microsoft.Xna.Framework;

namespace GolfBrandSim.Game.UI;

/// <summary>One table row: its cells, the golfer (or other thing) it is about, if clicking it does something, and whether it is highlighted.</summary>
public sealed record TableRow(string[] Cells, Guid? GolferId = null, bool Highlight = false);

/// <summary>
/// A UiToolkit table with sorting, scrolling and clickable golfer rows. A screen keeps one per table.
/// Clicking a header sorts by that column; clicking it again reverses the order, and a third click
/// returns to the table's own order. Draw remembers what it showed so the next HandleInput can hit-test it.
/// </summary>
public sealed class SortableTable
{
    private readonly TableScroller _scroller = new();
    private IReadOnlyList<TableRow> _shown = [];
    private Rectangle _bounds;
    private int[] _widths = [];
    private Point _mouse;
    private Guid? _scrollTo;

    public int SortColumn { get; private set; } = -1;

    public bool Descending { get; private set; }

    /// <summary>The column of the latest row click, for tables where one column does something of its own.</summary>
    public int ClickedColumn { get; private set; } = -1;

    /// <summary>Scrolling, header sorting and row clicks. Returns the golfer of a clicked row, if it has one.</summary>
    public Guid? HandleInput(InputState input)
    {
        _mouse = input.MousePosition;
        if (_widths.Length == 0)
            return null;

        _scroller.HandleWheel(input, _bounds);
        if (!input.IsNewLeftClick() || !_bounds.Contains(_mouse))
            return null;

        if (_mouse.Y < _bounds.Y + UiToolkit.TableHeaderHeight)
        {
            var column = ColumnAt(_mouse.X);
            if (column >= 0)
                ToggleSort(column);
            return null;
        }

        ClickedColumn = ColumnAt(_mouse.X);
        return RowAt(_mouse)?.GolferId;
    }

    public void ToggleSort(int column)
    {
        if (SortColumn != column)
        {
            SortColumn = column;
            Descending = false;
        }
        else if (!Descending)
        {
            Descending = true;
        }
        else
        {
            SortColumn = -1;
            Descending = false;
        }

        _scroller.Reset();
    }

    public void ClearSort()
    {
        SortColumn = -1;
        Descending = false;
        _scroller.Reset();
    }

    public void ResetScroll() => _scroller.Reset();

    /// <summary>Scrolls this golfer's row into view the next time the table is drawn.</summary>
    public void ScrollTo(Guid golferId) => _scrollTo = golferId;

    /// <summary>Scrolls the first highlighted row into view the next time the table is drawn.</summary>
    public void ScrollToHighlight() => _scrollTo = Guid.Empty;

    public void Draw(
        UiContext ui,
        Rectangle bounds,
        IReadOnlyList<string> headers,
        IReadOnlyList<int> widths,
        IReadOnlyList<TableRow> rows,
        bool showHint = true)
    {
        _bounds = bounds;
        _widths = UiToolkit.FitColumns(widths.Take(headers.Count).ToArray(), bounds.Width);
        _shown = Sort(rows, row => row.Cells, SortColumn, Descending);

        var cells = _shown.Select(row => row.Cells).ToArray();
        if (_scrollTo is { } target)
        {
            _scrollTo = null;
            _scroller.Window(cells, bounds);
            var index = target == Guid.Empty
                ? _shown.ToList().FindIndex(row => row.Highlight)
                : _shown.ToList().FindIndex(row => row.GolferId == target);
            if (index >= 0)
                _scroller.BringIntoView(index, bounds);
        }

        var window = _scroller.Window(cells, bounds);
        var highlighted = _shown.ToList().FindIndex(row => row.Highlight) - _scroller.Offset;
        var hovered = RowIndexAt(_mouse);
        var hoverable = hovered >= 0 && _scroller.Offset + hovered < _shown.Count && _shown[_scroller.Offset + hovered].GolferId is not null;

        UiToolkit.DrawTable(ui, bounds, headers, widths, window, highlighted,
            hoverable ? hovered : -1, SortColumn, Descending);
        if (showHint)
            _scroller.DrawHint(ui, bounds);
    }

    /// <summary>
    /// Orders items by one column's text, keeping ties in their original order. Numbers, money (25K, 1.4M),
    /// percentages, places (1ST, P3, T5) and weeks (WK 07) compare by value; blanks and "-" always go last.
    /// </summary>
    public static IReadOnlyList<T> Sort<T>(IReadOnlyList<T> items, Func<T, string[]> cellsOf, int column, bool descending)
    {
        if (column < 0)
            return items;

        string Cell(T item)
        {
            var cells = cellsOf(item);
            return column < cells.Length ? cells[column] : string.Empty;
        }

        var comparer = Comparer<T>.Create((x, y) =>
        {
            var a = Cell(x);
            var b = Cell(y);
            var blankA = IsBlank(a);
            var blankB = IsBlank(b);
            if (blankA || blankB)
                return blankA == blankB ? 0 : blankA ? 1 : -1;

            var result = CompareCells(a, b);
            return descending ? -result : result;
        });

        return items.OrderBy(item => item, comparer).ToList();
    }

    /// <summary>Values first, by size; then text, alphabetically.</summary>
    public static int CompareCells(string a, string b)
    {
        var numberA = NumericValue(a);
        var numberB = NumericValue(b);
        if (numberA is { } x && numberB is { } y)
            return x.CompareTo(y);
        if (numberA is not null)
            return -1;
        if (numberB is not null)
            return 1;

        return string.CompareOrdinal(Clean(a), Clean(b));
    }

    /// <summary>The number a cell shows, or null for text: "1.4M" is 1,400,000, "6%" is 6, "3RD" and "P3" are 3.</summary>
    public static double? NumericValue(string text)
    {
        var match = NumberRegex.Match(Clean(text));
        if (!match.Success || !double.TryParse(match.Groups["n"].Value.Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
            return null;

        value *= match.Groups["unit"].Value switch
        {
            "K" => 1_000,
            "M" => 1_000_000,
            _ => 1
        };
        return match.Groups["sign"].Value == "-" ? -value : value;
    }

    private static bool IsBlank(string text) => string.IsNullOrWhiteSpace(text) || text.Trim() == "-";

    // Standings mark your golfers with a leading "*"; it shouldn't move them in the order.
    private static string Clean(string text) => text.TrimStart('*', ' ').Trim();

    // A plain compiled Regex, not [GeneratedRegex]: the generator embeds binary lookup tables as strings,
    // which the font-safety test (every literal must be drawable ASCII) rightly flags.
    private static readonly Regex NumberRegex =
        new(@"^(?:WK |P|T)?(?<sign>[+-])?(?<n>\d[\d,]*(?:\.\d+)?|\.\d+)\s*(?<unit>K|M|%|ST|ND|RD|TH)?$", RegexOptions.Compiled);

    private int ColumnAt(int x)
    {
        var left = _bounds.X;
        for (var i = 0; i < _widths.Length; i++)
        {
            if (x >= left && x < left + _widths[i])
                return i;
            left += _widths[i];
        }

        return -1;
    }

    /// <summary>The on-screen row index under the point, or -1.</summary>
    private int RowIndexAt(Point point)
    {
        if (!_bounds.Contains(point))
            return -1;

        var relative = point.Y - _bounds.Y - UiToolkit.TableHeaderHeight;
        if (relative < 0)
            return -1;

        var row = relative / UiToolkit.TableRowHeight;
        return row < TableScroller.VisibleRows(_bounds) ? row : -1;
    }

    private TableRow? RowAt(Point point)
    {
        var row = RowIndexAt(point);
        if (row < 0)
            return null;

        var index = _scroller.Offset + row;
        return index < _shown.Count ? _shown[index] : null;
    }
}
