using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Simulation;
using GolfBrandSim.Game.App;
using GolfBrandSim.Game.UI;
using Microsoft.Xna.Framework;

namespace GolfBrandSim.Game.Screens;

public sealed class DashboardScreen : IScreen
{
    public string TabLabel => "DASHBOARD";

    private readonly SortableTable _contractTable = new();
    private readonly SortableTable _raceTable = new();
    private readonly Action<Guid>? _openGolfer;

    public DashboardScreen(Action<Guid>? openGolfer = null) => _openGolfer = openGolfer;

    public void HandleInput(InputState input, GameSession session, Rectangle bounds)
    {
        if (_contractTable.HandleInput(input) is { } golferId)
            _openGolfer?.Invoke(golferId);
        _raceTable.HandleInput(input);
    }

    public void Draw(UiContext ui, GameSession session, Rectangle bounds)
    {
        var state = session.State;
        var nextTournament = state.NextTournament;
        var lastWeek = state.LastWeekResult;

        var rankings = BrandValueService.Rankings(state);
        var rank = rankings.ToList().FindIndex(e => e.IsPlayer) + 1;
        var activeContracts = state.PlayerBrand.Contracts.Count(c => c.IsActiveForWeek(state.CurrentWeekNumber));

        var cards = new Rectangle(bounds.X, bounds.Y, bounds.Width, 100);
        UiToolkit.DrawSummaryCard(ui, UiToolkit.CardSlot(cards, 5, 0), "BRAND VALUE", Formatters.Money(BrandValueService.PlayerValue(state)), $"{Formatters.Ordinal(rank)} OF {rankings.Count} BRANDS");
        UiToolkit.DrawSummaryCard(ui, UiToolkit.CardSlot(cards, 5, 1), "CASH", Formatters.Money(state.PlayerBrand.CashBalance), "WORKING CAPITAL");
        UiToolkit.DrawSummaryCard(ui, UiToolkit.CardSlot(cards, 5, 2), "NEXT EVENT", nextTournament?.Name ?? "SEASON COMPLETE", nextTournament?.IsMajor == true ? "MAJOR WEEK" : "STANDARD WEEK");
        UiToolkit.DrawSummaryCard(ui, UiToolkit.CardSlot(cards, 5, 3), "SPONSORED", activeContracts.ToString(), $"{state.PlayerBrand.Products.Count(p => p.IsActive)} PRODUCTS ON SALE");
        UiToolkit.DrawSummaryCard(ui, UiToolkit.CardSlot(cards, 5, 4), "LAST NET", lastWeek is null ? "NO RESULT" : Formatters.Money(lastWeek.NetCashChange), lastWeek is null ? "SIMULATE FIRST WEEK" : Formatters.WeekLabel(lastWeek.WeekNumber));

        var contractsBounds = GetContractsPanelBounds(bounds);
        var leftWidth = contractsBounds.Width;
        UiToolkit.DrawPanel(ui, contractsBounds, "SPONSORED GOLFERS");

        var contractRows = state.PlayerBrand.Contracts
            .Select(contract => new TableRow(BuildContractRow(contract, state), contract.GolferId))
            .ToArray();

        _contractTable.Draw(ui, GetContractTableBounds(contractsBounds), ["NAME", "OVR", "SHARE", "RETAINER", "LAST FINISH"],
            [210, 60, 100, 110, 120], contractRows);

        var researchBounds = new Rectangle(contractsBounds.Right + 20, bounds.Y + 130, bounds.Width - leftWidth - 20, bounds.Height - 130);
        // The season goal: highest brand value (cash + products + exposure) after the last week.
        UiToolkit.DrawPanel(ui, researchBounds, "SEASON RACE");
        var goalSpace = researchBounds.Width - 32 - ui.MeasureText("SEASON RACE", 2).X - 16;
        var goal = new[] { "MOST VALUABLE BRAND AFTER WK 36 WINS", "TOP BRAND VALUE AT WK 36 WINS", "GOAL: TOP AT WK 36" }
            .FirstOrDefault(text => ui.MeasureText(text, 1).X <= goalSpace);
        if (goal is not null)
            ui.DrawText(goal, new Vector2(researchBounds.Right - 16 - ui.MeasureText(goal, 1).X, researchBounds.Y + 14), Theme.TextMuted, 1);

        var raceRows = rankings
            .Select((entry, index) => new TableRow(
            [
                Formatters.Ordinal(index + 1),
                entry.IsPlayer ? $"{entry.Name.ToUpperInvariant()} (YOU)" : entry.Name.ToUpperInvariant(),
                Formatters.Money(entry.Value),
                entry.Golfers.ToString()
            ], Highlight: entry.IsPlayer))
            .ToArray();

        var raceTable = new Rectangle(researchBounds.X + 16, researchBounds.Y + 52, researchBounds.Width - 32,
            UiToolkit.TableHeaderHeight + rankings.Count * UiToolkit.TableRowHeight + 1);
        _raceTable.Draw(ui, raceTable, ["POS", "BRAND", "VALUE", "GOLFERS"], [60, 250, 100, 90], raceRows, showHint: false);

        var notesTop = raceTable.Bottom + 12;
        var notesBounds = new Rectangle(researchBounds.X + 16, notesTop, researchBounds.Width - 32, researchBounds.Bottom - 16 - notesTop);
        UiToolkit.DrawPanel(ui, notesBounds, "WEEKLY SNAPSHOT");

        var winner = lastWeek?.TournamentResult.Winner;
        var lines = new List<string>();
        if (state.IsSeasonComplete)
            lines.Add(rank == 1 ? "SEASON OVER - YOUR BRAND WINS THE RACE!" : $"SEASON OVER - YOU FINISHED {Formatters.Ordinal(rank)} OF {rankings.Count}");
        lines.AddRange(new[]
        {
            // Paired up so the summary takes two lines and fits below the week's notices.
            lastWeek is null
                ? "SIMULATE A WEEK TO GENERATE TOUR RESULTS"
                : $"{lastWeek.TournamentResult.Tournament.Name}: {winner?.Golfer.FullName.ToUpperInvariant()} WON ({winner?.TotalScore})",
            lastWeek is null
                ? "RESEARCH WILL UNLOCK NEW PRODUCT CATEGORIES"
                : $"SPONSOR INCOME {Formatters.Money(lastWeek.SponsorshipIncome)}   PRODUCT PROFIT {Formatters.Money(lastWeek.ProductProfit)}"
        });

        // This week's news (rival bids, lost golfers, expiring deals) comes first, in the small font.
        var y = notesBounds.Y + 52;
        foreach (var notice in state.Notices)
        {
            if (y + ui.PixelFont.LineHeight(1) > notesBounds.Bottom - 8)
                break;
            var color = notice.Contains("AWAY FROM YOU") || notice.Contains(" BID FOR ") ? Theme.Negative : Theme.AccentHighlight;
            ui.DrawText(ui.FitText(notice, notesBounds.Width - 36), new Vector2(notesBounds.X + 18, y), color, 1);
            y += 20;
        }

        if (state.Notices.Count > 0)
            y += 6;

        // Small font, like the notices, so the whole summary fits even on a 720p screen.
        foreach (var line in lines)
        {
            if (y + ui.PixelFont.LineHeight(1) > notesBounds.Bottom - 8)
                break;
            ui.DrawText(ui.FitText(line, notesBounds.Width - 36), new Vector2(notesBounds.X + 18, y), Theme.TextPrimary, 1);
            y += 20;
        }
    }

    // Left panel takes ~55% of the width, the research column the rest, at any resolution.
    private static Rectangle GetContractsPanelBounds(Rectangle bounds) =>
        new(bounds.X, bounds.Y + 130, (bounds.Width - 20) * 55 / 100, bounds.Height - 130);

    private static Rectangle GetContractTableBounds(Rectangle panel) =>
        new(panel.X + 16, panel.Y + 52, panel.Width - 32, panel.Height - 68 - TableScroller.HintHeight);

    private static string[] BuildContractRow(SponsorshipContract contract, GameState state)
    {
        var golfer = state.Golfers.Single(entry => entry.Id == contract.GolferId);
        var standing = state.LastWeekResult?.TournamentResult.Standings.FirstOrDefault(entry => entry.Golfer.Id == golfer.Id);

        return
        [
            golfer.FullName.ToUpperInvariant(),
            golfer.Overall.ToString(),
            Formatters.Percent(contract.WinningsShareRate),
            Formatters.Money(contract.WeeklyRetainer),
            standing is null ? "PENDING" : $"P{standing.Place}"
        ];
    }
}