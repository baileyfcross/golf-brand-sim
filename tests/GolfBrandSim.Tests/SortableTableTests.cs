using GolfBrandSim.Game.UI;
using Xunit;

namespace GolfBrandSim.Tests;

public sealed class SortableTableTests
{
    [Theory]
    [InlineData("42", 42)]
    [InlineData("1.4M", 1_400_000)]
    [InlineData("25K", 25_000)]
    [InlineData("-3.2K", -3_200)]
    [InlineData("6%", 6)]
    [InlineData("3RD", 3)]
    [InlineData("P12", 12)]
    [InlineData("T5", 5)]
    [InlineData("WK 07", 7)]
    [InlineData("* 9", 9)]
    public void NumericValue_ReadsTheNumberACellShows(string cell, double expected)
    {
        Assert.Equal(expected, SortableTable.NumericValue(cell));
    }

    [Theory]
    [InlineData("SCOTTIE")]
    [InlineData("MC 145")]
    [InlineData("ACTIVE")]
    public void NumericValue_IsNullForText(string cell)
    {
        Assert.Null(SortableTable.NumericValue(cell));
    }

    [Fact]
    public void Sort_OrdersMoneyByValueNotByText()
    {
        string[][] rows = [["900K"], ["1.4M"], ["12K"], ["-"], ["2M"]];

        var ascending = SortableTable.Sort(rows, r => r, 0, descending: false).Select(r => r[0]);
        var descending = SortableTable.Sort(rows, r => r, 0, descending: true).Select(r => r[0]);

        Assert.Equal(["12K", "900K", "1.4M", "2M", "-"], ascending);
        // Blanks stay at the bottom either way.
        Assert.Equal(["2M", "1.4M", "900K", "12K", "-"], descending);
    }

    [Fact]
    public void Sort_PutsMissedCutsAfterFinishersAndKeepsTiesInOrder()
    {
        string[][] rows = [["B", "MC 150"], ["A", "280"], ["C", "275"], ["D", "280"]];

        var sorted = SortableTable.Sort(rows, r => r, 1, descending: false).Select(r => r[0]);

        Assert.Equal(["C", "A", "D", "B"], sorted);
    }

    [Fact]
    public void Sort_WithNoColumnKeepsTheTablesOwnOrder()
    {
        string[][] rows = [["B"], ["A"]];

        Assert.Same(rows, SortableTable.Sort(rows, r => r, -1, descending: false));
    }

    [Fact]
    public void ToggleSort_CyclesAscendingDescendingThenOff()
    {
        var table = new SortableTable();

        table.ToggleSort(2);
        Assert.Equal((2, false), (table.SortColumn, table.Descending));
        table.ToggleSort(2);
        Assert.Equal((2, true), (table.SortColumn, table.Descending));
        table.ToggleSort(2);
        Assert.Equal((-1, false), (table.SortColumn, table.Descending));

        // A different column starts again from ascending.
        table.ToggleSort(1);
        table.ToggleSort(3);
        Assert.Equal((3, false), (table.SortColumn, table.Descending));
    }
}
