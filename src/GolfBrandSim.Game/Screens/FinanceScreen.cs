using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Enums;
using GolfBrandSim.Core.Simulation;
using GolfBrandSim.Game.App;
using GolfBrandSim.Game.UI;
using Microsoft.Xna.Framework;

namespace GolfBrandSim.Game.Screens;

public sealed class FinanceScreen : IScreen
{
    public string TabLabel => "FINANCE";

    private readonly SortableTable _table = new();
    private readonly Hotspots _hot = new();
    private string _message = "";
    private int _messageWeek;

    public void HandleInput(InputState input, GameSession session, Rectangle bounds)
    {
        _table.HandleInput(input);
        _hot.Handle(input);
    }

    public void Draw(UiContext ui, GameSession session, Rectangle bounds)
    {
        var ledger = session.State.FinanceLedger.Entries;
        var productRevenue = ledger.Where(entry => entry.Type == FinanceEntryType.ProductRevenue).Sum(entry => entry.Amount);
        var sponsorshipRevenue = ledger.Where(entry => entry.Type == FinanceEntryType.SponsorshipIncome).Sum(entry => entry.Amount);
        var operatingCost = ledger
            .Where(entry => entry.Type is FinanceEntryType.OperatingExpense or FinanceEntryType.Overhead or FinanceEntryType.Overdraft
                or FinanceEntryType.DealEnded)
            .Sum(entry => entry.Amount);

        var cards = new Rectangle(bounds.X, bounds.Y, bounds.Width, 100);
        UiToolkit.DrawSummaryCard(ui, UiToolkit.CardSlot(cards, 5, 0), "CASH", Formatters.Money(session.State.PlayerBrand.CashBalance), "CURRENT BALANCE");
        UiToolkit.DrawSummaryCard(ui, UiToolkit.CardSlot(cards, 5, 1), "PRODUCTS", Formatters.Money(productRevenue), "SEASON TO DATE");
        UiToolkit.DrawSummaryCard(ui, UiToolkit.CardSlot(cards, 5, 2), "SPONSORSHIP", Formatters.Money(sponsorshipRevenue), "SEASON TO DATE");
        UiToolkit.DrawSummaryCard(ui, UiToolkit.CardSlot(cards, 5, 3), "COSTS", Formatters.Money(operatingCost), "RETAINERS + RUNNING");
        UiToolkit.DrawSummaryCard(ui, UiToolkit.CardSlot(cards, 5, 4), "LAST WEEK", session.State.LastWeekResult is null ? "NO DATA" : Formatters.Money(session.State.LastWeekResult.NetCashChange), "NET CHANGE");

        UiToolkit.DrawPanel(ui, LedgerBounds(bounds), "LEDGER");

        var rows = ledger
            .OrderByDescending(entry => entry.WeekNumber)
            .Select(entry => new TableRow(
            [
                entry.WeekNumber == 0 ? "START" : Formatters.WeekLabel(entry.WeekNumber),
                Formatters.LedgerType(entry.Type),
                entry.Description.ToUpperInvariant(),
                Formatters.Money(entry.Amount)
            ]))
            .ToArray();

        _table.Draw(ui, GetTableBounds(bounds), ["WEEK", "TYPE", "DETAIL", "AMOUNT"], [80, 160, 330, 100], rows);
        DrawBank(ui, session.State, BankBounds(bounds));
    }

    private void DrawBank(UiContext ui, GameState state, Rectangle panel)
    {
        _hot.Clear();
        if (_messageWeek != state.TotalWeek)
            _message = "";

        var brand = state.PlayerBrand;
        UiToolkit.DrawPanel(ui, panel, "BANK");
        var x = panel.X + 16;
        var width = panel.Width - 32;
        var y = panel.Y + 52;

        void Line(string text, Color color)
        {
            ui.DrawText(ui.FitText(text, width), new Vector2(x, y), color, 1);
            y += 20;
        }

        Line($"LOANS OWED {BankService.Owed(brand):N0}   LIMIT {BankService.Limit(state):N0}", Theme.TextPrimary);
        Line($"THE LIMIT IS HALF YOUR BRAND VALUE, UP TO {Formatters.Money(BankService.MaxDebt)}", Theme.TextMuted);
        Line(BankService.Warning(state) ?? $"BELOW ZERO: {Formatters.Percent(BankService.OverdraftWeeklyRate)} A WEEK, BANKRUPT AFTER {BankService.WeeksToRecover} WKS",
            BankService.Warning(state) is null ? Theme.TextMuted : Theme.Negative);
        y += 6;

        Line($"BORROW FOR {BankService.LoanWeeks} WEEKS", Theme.TextMuted);
        const int buttonHeight = 32;
        var buttonWidth = (width - 10) / 2;
        for (var i = 0; i < BankService.LoanSizes.Count; i++)
        {
            var amount = BankService.LoanSizes[i];
            var button = new Rectangle(x + i % 2 * (buttonWidth + 10), y + i / 2 * (buttonHeight + 8), buttonWidth, buttonHeight);
            var allowed = BankService.WhyNotBorrow(state, amount) is null;
            Button(ui, button, $"{Formatters.Money(amount)} - {BankService.WeeklyPayment(amount):N0} A WEEK", allowed,
                () => Say(state, BankService.Borrow(state, amount) ?? $"BORROWED {amount:N0}"));
        }

        y += (BankService.LoanSizes.Count + 1) / 2 * (buttonHeight + 8) + 6;
        if (brand.Loans.Count > 0)
            Line("YOUR LOANS", Theme.TextMuted);
        foreach (var loan in brand.Loans)
        {
            var button = new Rectangle(panel.Right - 16 - 100, y, 100, 24);
            var left = loan.WeeksLeft == 1 ? "1 WK" : $"{loan.WeeksLeft} WKS";
            ui.DrawText(ui.FitText($"{loan.Balance:N0} LEFT, {loan.WeeklyPayment:N0} A WEEK, {left}", width - 110), new Vector2(x, y + 5), Theme.TextPrimary, 1);
            Button(ui, button, "PAY OFF", !state.IsBankrupt && brand.CashBalance >= loan.Balance,
                () => Say(state, BankService.Repay(state, loan) ?? $"PAID OFF {loan.Balance:N0}"));
            y += 30;
        }

        if (_message.Length > 0)
            ui.DrawText(ui.FitText(_message, width), new Vector2(x, panel.Bottom - 26), Theme.AccentHighlight, 1);
    }

    private void Say(GameState state, string message)
    {
        _message = message;
        _messageWeek = state.TotalWeek;
    }

    /// <summary>Greyed-out buttons still take clicks, so the bank can say why not.</summary>
    private void Button(UiContext ui, Rectangle bounds, string label, bool enabled, Action click)
    {
        var hovered = enabled && _hot.IsHovered(bounds);
        ui.FillRectangle(bounds, hovered ? Theme.AccentHighlight : enabled ? Theme.Accent : Theme.PanelRaised);
        ui.DrawBorder(bounds, enabled ? Theme.AccentHighlight : Theme.PanelBorder, 1);
        ui.DrawCenteredText(ui.FitText(label, bounds.Width - 8), bounds, enabled ? Theme.Header : Theme.TextMuted, 1);
        _hot.Click(bounds, click);
    }

    private static Rectangle LedgerBounds(Rectangle bounds) =>
        new(bounds.X, bounds.Y + 130, (bounds.Width - 20) * 60 / 100, bounds.Height - 130);

    private static Rectangle BankBounds(Rectangle bounds)
    {
        var ledger = LedgerBounds(bounds);
        return new Rectangle(ledger.Right + 20, ledger.Y, bounds.Right - ledger.Right - 20, ledger.Height);
    }

    private static Rectangle GetTableBounds(Rectangle bounds) =>
        new(bounds.X + 16, bounds.Y + 182, LedgerBounds(bounds).Width - 32, bounds.Height - 198 - TableScroller.HintHeight);
}