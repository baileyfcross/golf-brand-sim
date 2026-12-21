using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Simulation;
using GolfBrandSim.Game.App;
using GolfBrandSim.Game.UI;
using Microsoft.Xna.Framework;

namespace GolfBrandSim.Game.Screens;

public sealed class TournamentResultsScreen : IScreen
{
    public string TabLabel => "RESULTS";

    private readonly SortableTable _table = new();
    private readonly Action<Guid>? _openGolfer;
    private int _lastWeekShown = -1;

    public TournamentResultsScreen(Action<Guid>? openGolfer = null) => _openGolfer = openGolfer;

    public void HandleInput(InputState input, GameSession session, Rectangle bounds)
    {
        if (_table.HandleInput(input) is { } golferId)
            _openGolfer?.Invoke(golferId);
    }

    public void Draw(UiContext ui, GameSession session, Rectangle bounds)
    {
        UiToolkit.DrawPanel(ui, bounds, "TOURNAMENT RESULTS");

        if (session.State.LastWeekResult is null)
        {
            ui.DrawText("NO TOURNAMENT PLAYED YET", new Vector2(bounds.X + 24, bounds.Y + 72), Theme.TextPrimary, 3);
            ui.DrawText("PRESS SPACE TO SIMULATE THE NEXT WEEK", new Vector2(bounds.X + 24, bounds.Y + 112), Theme.TextMuted, 2);
            return;
        }

        var weekResult = session.State.LastWeekResult;
        var tournament = weekResult.TournamentResult.Tournament;
        var winner = weekResult.TournamentResult.Winner;

        var cards = new Rectangle(bounds.X + 16, bounds.Y + 52, bounds.Width - 32, 100);
        UiToolkit.DrawSummaryCard(ui, UiToolkit.CardSlot(cards, 5, 0), tournament.Name.ToUpperInvariant(), winner.Golfer.FullName.ToUpperInvariant(), $"WINNING SCORE {winner.TotalScore}");
        UiToolkit.DrawSummaryCard(ui, UiToolkit.CardSlot(cards, 5, 1), "CUT", weekResult.TournamentResult.CutScore.ToString(), "AFTER ROUND TWO");
        UiToolkit.DrawSummaryCard(ui, UiToolkit.CardSlot(cards, 5, 2), "SPONSOR INCOME", Formatters.Money(weekResult.SponsorshipIncome), "THIS WEEK");
        UiToolkit.DrawSummaryCard(ui, UiToolkit.CardSlot(cards, 5, 3), "PRODUCT PROFIT", Formatters.Money(weekResult.ProductProfit), "THIS WEEK");
        UiToolkit.DrawSummaryCard(ui, UiToolkit.CardSlot(cards, 5, 4), "NET CASH", Formatters.Money(weekResult.NetCashChange), Formatters.WeekLabel(weekResult.WeekNumber));

        if (_lastWeekShown != weekResult.WeekNumber)
        {
            _lastWeekShown = weekResult.WeekNumber;
            _table.ResetScroll();
        }

        var rows = weekResult.TournamentResult.Standings
            .Select(standing => new TableRow(BuildRow(standing, session.State), standing.Golfer.Id))
            .ToArray();

        _table.Draw(ui, GetTableBounds(bounds), ["POS", "GOLFER", "TOTAL", "PAYOUT", "SPONSORED"], [90, 320, 120, 160, 160], rows);
    }

    private static Rectangle GetTableBounds(Rectangle bounds) =>
        new(bounds.X + 16, bounds.Y + 180, bounds.Width - 32, bounds.Height - 196 - TableScroller.HintHeight);

    private static string[] BuildRow(TournamentStanding standing, GameState state)
    {
        var sponsored = state.PlayerBrand.Contracts.Any(contract => contract.GolferId == standing.Golfer.Id);
        return
        [
            $"P{standing.Place}",
            standing.Golfer.FullName.ToUpperInvariant(),
            standing.MadeCut ? standing.TotalScore.ToString() : $"MC {standing.TotalScore}",
            standing.PrizeMoney <= 0m ? "NO PAY" : Formatters.Money(standing.PrizeMoney),
            sponsored ? "YES" : "NO"
        ];
    }
}