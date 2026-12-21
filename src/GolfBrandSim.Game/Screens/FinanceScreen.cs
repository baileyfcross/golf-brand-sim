using GolfBrandSim.Core.Enums;
using GolfBrandSim.Core.Simulation;
using GolfBrandSim.Game.App;
using GolfBrandSim.Game.UI;
using Microsoft.Xna.Framework;

namespace GolfBrandSim.Game.Screens;

public sealed class FinanceScreen : IScreen
{
    public string TabLabel => "FINANCE";

    private readonly TableScroller _scroller = new();

    public void HandleInput(InputState input, GameSession session, Rectangle bounds)
    {
        _scroller.HandleWheel(input, GetTableBounds(bounds));
    }

    public void Draw(UiContext ui, GameSession session, Rectangle bounds)
    {
        var ledger = session.State.FinanceLedger.Entries;
        var productRevenue = ledger.Where(entry => entry.Type == FinanceEntryType.ProductRevenue).Sum(entry => entry.Amount);
        var sponsorshipRevenue = ledger.Where(entry => entry.Type == FinanceEntryType.SponsorshipIncome).Sum(entry => entry.Amount);
        var operatingCost = ledger
            .Where(entry => entry.Type is FinanceEntryType.OperatingExpense or FinanceEntryType.Overhead)
            .Sum(entry => entry.Amount);

        var cards = new Rectangle(bounds.X, bounds.Y, bounds.Width, 100);
        UiToolkit.DrawSummaryCard(ui, UiToolkit.CardSlot(cards, 5, 0), "CASH", Formatters.Money(session.State.PlayerBrand.CashBalance), "CURRENT BALANCE");
        UiToolkit.DrawSummaryCard(ui, UiToolkit.CardSlot(cards, 5, 1), "PRODUCTS", Formatters.Money(productRevenue), "SEASON TO DATE");
        UiToolkit.DrawSummaryCard(ui, UiToolkit.CardSlot(cards, 5, 2), "SPONSORSHIP", Formatters.Money(sponsorshipRevenue), "SEASON TO DATE");
        UiToolkit.DrawSummaryCard(ui, UiToolkit.CardSlot(cards, 5, 3), "COSTS", Formatters.Money(operatingCost), "RETAINERS + RUNNING");
        UiToolkit.DrawSummaryCard(ui, UiToolkit.CardSlot(cards, 5, 4), "LAST WEEK", session.State.LastWeekResult is null ? "NO DATA" : Formatters.Money(session.State.LastWeekResult.NetCashChange), "NET CHANGE");

        UiToolkit.DrawPanel(ui, new Rectangle(bounds.X, bounds.Y + 130, bounds.Width, bounds.Height - 130), "LEDGER");

        var rows = ledger
            .OrderByDescending(entry => entry.WeekNumber)
            .Select(entry => new[]
            {
                entry.WeekNumber == 0 ? "START" : Formatters.WeekLabel(entry.WeekNumber),
                Formatters.LedgerType(entry.Type),
                entry.Description.ToUpperInvariant(),
                Formatters.Money(entry.Amount)
            })
            .ToArray();

        var tableBounds = GetTableBounds(bounds);
        UiToolkit.DrawTable(
            ui,
            tableBounds,
            ["WEEK", "TYPE", "DETAIL", "AMOUNT"],
            [100, 180, 540, 160],
            _scroller.Window(rows, tableBounds));
        _scroller.DrawHint(ui, tableBounds);
    }

    private static Rectangle GetTableBounds(Rectangle bounds) =>
        new(bounds.X + 16, bounds.Y + 182, bounds.Width - 32, bounds.Height - 198 - TableScroller.HintHeight);
}