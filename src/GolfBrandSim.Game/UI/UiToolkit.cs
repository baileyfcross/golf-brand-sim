using Microsoft.Xna.Framework;

namespace GolfBrandSim.Game.UI;

public static class UiToolkit
{
    public const int TableHeaderHeight = 32;
    public const int TableRowHeight = 28;

    public static void DrawPanel(UiContext ui, Rectangle bounds, string title)
    {
        ui.FillRectangle(bounds, Theme.Panel);
        ui.DrawBorder(bounds, Theme.PanelBorder, 2);

        var titleBounds = new Rectangle(bounds.X, bounds.Y, bounds.Width, 44);
        ui.FillRectangle(titleBounds, Theme.PanelRaised);
        ui.DrawBorder(titleBounds, Theme.PanelBorder, 2);
        ui.DrawText(title, new Vector2(bounds.X + 14, bounds.Y + (44 - ui.PixelFont.LineHeight(2)) / 2), Theme.TextPrimary, 2);
    }

    public static void DrawSummaryCard(UiContext ui, Rectangle bounds, string label, string value, string footer)
    {
        ui.FillRectangle(bounds, Theme.PanelRaised);
        ui.DrawBorder(bounds, Theme.PanelBorder, 2);

        ui.DrawText(ui.FitText(label, bounds.Width - 28), new Vector2(bounds.X + 14, bounds.Y + 10), Theme.TextMuted, 1);
        // Long values (event names) drop to the small font before being cut short.
        var valueScale = ui.MeasureText(value, 2).X <= bounds.Width - 28 ? 2 : 1;
        ui.DrawText(ui.FitText(value, bounds.Width - 28, valueScale), new Vector2(bounds.X + 14, bounds.Y + (valueScale == 2 ? 34 : 38)), Theme.TextPrimary, valueScale);
        ui.DrawText(ui.FitText(footer, bounds.Width - 28), new Vector2(bounds.X + 14, bounds.Bottom - 8 - ui.PixelFont.LineHeight(1)), Theme.TextMuted, 1);
    }

    /// <summary>Splits a strip into equal-width cards with a gap between them, so card rows fit any window width.</summary>
    public static Rectangle CardSlot(Rectangle strip, int count, int index, int gap = 20)
    {
        var width = (strip.Width - gap * (count - 1)) / count;
        return new Rectangle(strip.X + index * (width + gap), strip.Y, width, strip.Height);
    }

    /// <summary>
    /// Scales a table's column widths, keeping their proportions, so together they fill the table exactly.
    /// Screens that hit-test columns must use this too, so clicks line up with what is drawn.
    /// </summary>
    public static int[] FitColumns(IReadOnlyList<int> columnWidths, int tableWidth)
    {
        var total = columnWidths.Sum();
        if (total <= 0 || tableWidth <= 0)
            return columnWidths.ToArray();

        var fitted = new int[columnWidths.Count];
        var used = 0;
        for (var i = 0; i < fitted.Length; i++)
        {
            fitted[i] = i == fitted.Length - 1 ? tableWidth - used : columnWidths[i] * tableWidth / total;
            used += fitted[i];
        }

        return fitted;
    }

    /// <summary>A small triangle: pointing up for ascending, down for descending.</summary>
    private static void DrawSortArrow(UiContext ui, Point centre, bool descending)
    {
        const int rows = 5;
        for (var i = 0; i < rows; i++)
        {
            var half = descending ? rows - 1 - i : i;
            ui.FillRectangle(new Rectangle(centre.X - half, centre.Y - rows / 2 + i, half * 2 + 1, 1), Theme.AccentHighlight);
        }
    }

    public static void DrawTable(
        UiContext ui,
        Rectangle bounds,
        IReadOnlyList<string> headers,
        IReadOnlyList<int> columnWidths,
        IReadOnlyList<string[]> rows,
        int highlightedRowIndex = -1,
        int hoveredRowIndex = -1,
        int sortColumn = -1,
        bool sortDescending = false)
    {
        columnWidths = FitColumns(columnWidths.Take(headers.Count).ToArray(), bounds.Width);
        ui.FillRectangle(bounds, Theme.Panel);
        ui.DrawBorder(bounds, Theme.PanelBorder, 1);

        var headerHeight = TableHeaderHeight;
        var rowHeight = TableRowHeight;
        var maxRows = Math.Max(0, (bounds.Height - headerHeight) / rowHeight);
        var textOffset = (rowHeight - ui.PixelFont.LineHeight(1)) / 2;

        var headerBounds = new Rectangle(bounds.X, bounds.Y, bounds.Width, headerHeight);
        ui.FillRectangle(headerBounds, Theme.PanelRaised);

        var cursorX = bounds.X;
        for (var index = 0; index < headers.Count; index++)
        {
            // Columns past the table's right edge are cut off instead of drawn outside it.
            var width = Math.Min(columnWidths[index], bounds.Right - cursorX);
            if (width <= 0)
                break;
            var cellBounds = new Rectangle(cursorX, bounds.Y, width, headerHeight);
            var sorted = index == sortColumn;
            if (sorted)
                ui.FillRectangle(cellBounds, Theme.HighlightRow);
            ui.DrawBorder(cellBounds, Theme.PanelBorder, 1);
            var textRoom = sorted ? width - 24 : width - 10;
            ui.DrawText(ui.FitText(headers[index], textRoom), new Vector2(cellBounds.X + 6, cellBounds.Y + (headerHeight - ui.PixelFont.LineHeight(1)) / 2),
                sorted ? Theme.AccentHighlight : Theme.TextPrimary, 1);
            if (sorted)
                DrawSortArrow(ui, new Point(cellBounds.Right - 12, cellBounds.Center.Y), sortDescending);
            cursorX += width;
        }

        for (var rowIndex = 0; rowIndex < Math.Min(rows.Count, maxRows); rowIndex++)
        {
            var rowBounds = new Rectangle(bounds.X, bounds.Y + headerHeight + rowIndex * rowHeight, bounds.Width, rowHeight);
            if (rowIndex == highlightedRowIndex)
            {
                ui.FillRectangle(rowBounds, Theme.HighlightRow);
            }
            else if (rowIndex == hoveredRowIndex)
            {
                ui.FillRectangle(rowBounds, Theme.HighlightRow * 0.6f);
            }

            cursorX = bounds.X;
            for (var columnIndex = 0; columnIndex < headers.Count; columnIndex++)
            {
                var columnWidth = Math.Min(columnWidths[columnIndex], bounds.Right - cursorX);
                if (columnWidth <= 0)
                    break;

                var cellBounds = new Rectangle(cursorX, rowBounds.Y, columnWidth, rowHeight);
                ui.DrawBorder(cellBounds, Theme.PanelBorder, 1);
                var value = columnIndex < rows[rowIndex].Length ? rows[rowIndex][columnIndex] : string.Empty;
                ui.DrawText(ui.FitText(value, cellBounds.Width - 10), new Vector2(cellBounds.X + 6, cellBounds.Y + textOffset), Theme.TextPrimary, 1);
                cursorX += columnWidths[columnIndex];
            }
        }
    }
}