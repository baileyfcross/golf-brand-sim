using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Simulation;
using GolfBrandSim.Game.App;
using GolfBrandSim.Game.UI;
using Microsoft.Xna.Framework;

namespace GolfBrandSim.Game.Screens;

public sealed class ContractsScreen : IScreen
{
    public string TabLabel => "CONTRACTS";

    private readonly SortableTable _table = new();
    private const int FeeColumn = 7;

    private readonly Action<Guid>? _openGolfer;
    private readonly Action? _dealEnded;
    private readonly Hotspots _hot = new();

    // The deal the player is being asked about, and the week they asked: advancing or leaving drops the question.
    private Guid? _ending;
    private int _endingWeek;

    public ContractsScreen(Action<Guid>? openGolfer = null, Action? dealEnded = null)
    {
        _openGolfer = openGolfer;
        _dealEnded = dealEnded;
    }

    public void HandleInput(InputState input, GameSession session, Rectangle bounds)
    {
        if (_ending is not null)
        {
            _hot.Handle(input);
            return;
        }

        if (_table.HandleInput(input) is not { } golferId)
            return;

        if (_table.ClickedColumn == FeeColumn && session.GetRivalBid(golferId) is null && !session.State.IsBankrupt)
        {
            _ending = golferId;
            _endingWeek = session.State.TotalWeek;
        }
        else
        {
            _openGolfer?.Invoke(golferId);
        }
    }

    public void Draw(UiContext ui, GameSession session, Rectangle bounds)
    {
        UiToolkit.DrawPanel(ui, bounds, "ACTIVE CONTRACTS");

        var state = session.State;
        var week = state.CurrentWeekNumber;
        var golferMap = state.Golfers.ToDictionary(g => g.Id);

        var rows = state.PlayerBrand.Contracts
            .Where(c => c.IsActiveForWeek(week))
            .Select(c =>
            {
                golferMap.TryGetValue(c.GolferId, out var golfer);
                var name = golfer?.FullName.ToUpperInvariant() ?? c.GolferId.ToString()[..8];
                var country = golfer?.CountryCode ?? "??";
                var ovr = golfer?.Overall.ToString() ?? "-";
                var duration = c.EndWeek - c.StartWeek + 1;
                var dealType = duration <= 20 ? "PROSPECT" : duration <= 38 ? "BALANCED" : "LONG TERM";
                var retainer = Formatters.Money(c.WeeklyRetainer);
                var share = Formatters.Percent(c.WinningsShareRate);
                var weeksLeft = Math.Max(0, c.EndWeek - week + 1).ToString();
                var status = session.GetRivalBid(c.GolferId) is not null
                    ? "RIVAL BID - ANSWER IN MARKET"
                    : session.IsInRenewalWindow(c.GolferId)
                        ? "RENEWAL OPEN - SEE MARKET"
                        : string.Empty;
                var fee = session.GetRivalBid(c.GolferId) is null ? Formatters.Money(session.FeeToEndDeal(c)) : "-";
                return new TableRow([name, country, ovr, dealType, retainer, share, weeksLeft, fee, status], c.GolferId);
            })
            .ToArray();

        _table.Draw(ui, GetTableBounds(bounds),
            ["GOLFER", "CTR", "OVR", "DEAL TYPE", "RETAINER/WK", "SHARE", "WKS LEFT", "FEE TO END", "STATUS"],
            [220, 50, 50, 110, 120, 70, 90, 110, 270], rows);

        const string hint = "CLICK A FEE TO END THAT DEAL EARLY";
        ui.DrawText(hint, new Vector2(bounds.Right - 16 - ui.MeasureText(hint, 1).X, bounds.Y + 14), Theme.TextMuted, 1);

        _hot.Clear();
        var contract = state.PlayerBrand.Contracts.FirstOrDefault(c => c.GolferId == _ending && c.IsActiveForWeek(week));
        if (contract is null || _endingWeek != state.TotalWeek)
            _ending = null;
        else
            DrawConfirm(ui, session, contract, bounds);
    }

    public static Rectangle ConfirmBounds(Rectangle bounds) =>
        new(bounds.Center.X - 340, bounds.Center.Y - 140, 680, 280);

    private void DrawConfirm(UiContext ui, GameSession session, SponsorshipContract contract, Rectangle bounds)
    {
        ui.FillRectangle(bounds, Color.Black * 0.6f);
        var panel = ConfirmBounds(bounds);
        UiToolkit.DrawPanel(ui, panel, "END THIS DEAL?");
        var x = panel.X + 24;
        var y = panel.Y + 56;
        var fee = session.FeeToEndDeal(contract);
        var weeksLeft = contract.EndWeek - session.State.CurrentWeekNumber + 1;
        var golfer = session.State.Golfers.FirstOrDefault(g => g.Id == contract.GolferId);
        var name = golfer?.FullName.ToUpperInvariant() ?? "THIS GOLFER";

        ui.DrawText(ui.FitText(name, panel.Width - 48, 2), new Vector2(x, y), Theme.TextPrimary, 2);
        y += 36;
        void Line(string text, Color color)
        {
            ui.DrawText(ui.FitText(text, panel.Width - 48), new Vector2(x, y), color, 1);
            y += 22;
        }

        Line($"FEE NOW {fee:N0}. SAVES {contract.WeeklyRetainer:N0} A WEEK FOR {weeksLeft} WEEK{(weeksLeft == 1 ? "" : "S")}.", Theme.TextPrimary);
        if (golfer is not null)
        {
            var (share, pay) = session.SeasonTotals(golfer);
            Line($"THIS SEASON: PRIZE SHARE {share:N0}, PAY {pay:N0}.", share >= pay ? Theme.Positive : Theme.Negative);
        }

        Line("YOU ALSO LOSE THE SALES THEY BRING IN.", Theme.TextMuted);
        Line($"THEY WON'T TALK TO YOU FOR {GameSession.DroppedLockoutWeeks} WEEKS, AND RIVALS CAN SIGN THEM.", Theme.TextMuted);
        if (session.State.PlayerBrand.CashBalance - fee < 0m)
            Line("YOUR CASH WILL BE BELOW ZERO AFTER THE FEE.", Theme.Negative);

        var end = new Rectangle(panel.Right - 24 - 300, panel.Bottom - 60, 300, 40);
        Button(ui, new Rectangle(x, end.Y, 300, 40), "KEEP THEM", Theme.PanelRaised, () => _ending = null);
        Button(ui, end, "END DEAL", Theme.Negative, () =>
        {
            _ending = null;
            if (!session.TryEndDeal(contract.GolferId, out _))
                return;
            _dealEnded?.Invoke();
            Fx.Instance.Announce("DEAL ENDED", Theme.Accent, $"{name} HAS LEFT YOUR BRAND", 1.5f);
        });
    }

    private void Button(UiContext ui, Rectangle area, string label, Color fill, Action click)
    {
        var hovered = _hot.IsHovered(area);
        ui.FillRectangle(area, hovered ? Theme.AccentHighlight : fill);
        ui.DrawBorder(area, hovered ? Theme.AccentHighlight : Theme.PanelBorder, 2);
        ui.DrawCenteredText(label, area, hovered ? Theme.Header : Theme.TextPrimary, 2);
        _hot.Click(area, click);
    }

    private static Rectangle GetTableBounds(Rectangle bounds) =>
        new(bounds.X + 16, bounds.Y + 52, bounds.Width - 32, bounds.Height - 68 - TableScroller.HintHeight);
}
