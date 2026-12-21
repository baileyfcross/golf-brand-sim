using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Simulation;
using GolfBrandSim.Game.App;
using GolfBrandSim.Game.UI;
using Microsoft.Xna.Framework;

namespace GolfBrandSim.Game.Screens;

public sealed class StandingsScreen : IScreen
{
    public string TabLabel => "STANDINGS";

    private static readonly string[] MainHeaders = ["RANK", "GOLFER", "CTR", "POINTS", "EVT", "CUT", "WINS", "MAJ", "TOP10", "EARNINGS"];
    private static readonly int[] MainWidths = [56, 212, 50, 72, 50, 50, 58, 50, 66, 116];
    private const int Gap = 16;
    private const int OursTitleHeight = 34;
    private const int OursSummaryHeight = 22;
    private const int MinOursWidth = 320;

    private readonly SortableTable _table = new();
    private readonly SortableTable _oursTable = new();
    private readonly Action<Guid>? _openGolfer;

    public StandingsScreen(Action<Guid>? openGolfer = null) => _openGolfer = openGolfer;

    public void HandleInput(InputState input, GameSession session, Rectangle bounds)
    {
        var clicked = _table.HandleInput(input) ?? _oursTable.HandleInput(input);
        if (clicked is { } golferId)
            _openGolfer?.Invoke(golferId);
    }

    public void Draw(UiContext ui, GameSession session, Rectangle bounds)
    {
        UiToolkit.DrawPanel(ui, bounds, "SEASON STANDINGS");

        var state = session.State;
        var golferMap = state.Golfers.ToDictionary(g => g.Id);
        var contractedIds = state.PlayerBrand.Contracts
            .Where(c => c.IsActiveForWeek(state.CurrentWeekNumber))
            .Select(c => c.GolferId)
            .ToHashSet();

        var ranked = state.SeasonStandings.GetRankedList();
        var rows = ranked
            .Select(entry =>
            {
                golferMap.TryGetValue(entry.Stats.GolferId, out var golfer);
                var name = golfer?.FullName.ToUpperInvariant() ?? entry.Stats.GolferId.ToString()[..8];
                var country = golfer?.CountryCode ?? "??";
                var sponsored = contractedIds.Contains(entry.Stats.GolferId) ? "* " : "  ";
                return new TableRow(new[]
                {
                    entry.Rank.ToString(),
                    sponsored + name,
                    country,
                    entry.Stats.Points.ToString(),
                    entry.Stats.EventsPlayed.ToString(),
                    entry.Stats.CutsMade.ToString(),
                    entry.Stats.Wins.ToString(),
                    entry.Stats.MajorWins.ToString(),
                    entry.Stats.Top10s.ToString(),
                    Formatters.Money(entry.Stats.Earnings)
                }, entry.Stats.GolferId);
            })
            .ToArray();

        // Right-aligned in the title bar, so it doesn't overlap the panel title.
        var headerNote = "* = YOUR SPONSORED GOLFER";
        ui.DrawText(headerNote, new Vector2(bounds.Right - 16 - ui.MeasureText(headerNote, 1).X, bounds.Y + 14), Theme.TextMuted, 1);

        _table.Draw(ui, GetTableBounds(bounds), MainHeaders, MainWidths, rows);

        DrawOurGolfers(ui, state, bounds, golferMap, contractedIds, ranked);
    }

    /// <summary>The brand's signed golfers only, in standings order, with their combined totals.</summary>
    private void DrawOurGolfers(
        UiContext ui,
        GameState state,
        Rectangle bounds,
        IReadOnlyDictionary<Guid, Golfer> golferMap,
        IReadOnlySet<Guid> contractedIds,
        IReadOnlyList<(GolferSeasonStats Stats, int Rank)> ranked)
    {
        var area = GetOursArea(bounds);
        ui.DrawText("YOUR GOLFERS", new Vector2(area.X + 2, area.Y + 2), Theme.TextPrimary, 2);

        // Golfers who haven't played an event yet have no standings entry; list them last with no rank.
        var ours = ranked.Where(e => contractedIds.Contains(e.Stats.GolferId))
            .Select(e => (Id: e.Stats.GolferId, Stats: (GolferSeasonStats?)e.Stats, Rank: e.Rank.ToString()))
            .Concat(contractedIds.Where(id => ranked.All(e => e.Stats.GolferId != id))
                .Select(id => (Id: id, Stats: (GolferSeasonStats?)null, Rank: "-")))
            .ToList();

        var wide = area.Width >= 560;
        string[] headers = wide
            ? ["RANK", "GOLFER", "POINTS", "EVT", "CUT", "WINS", "MAJ", "TOP10", "EARNINGS"]
            : ["#", "GOLFER", "PTS", "WINS", "EARNED"];
        int[] widths = wide ? [56, 210, 72, 50, 50, 58, 50, 58, 116] : [36, 150, 56, 54, 76];

        var rows = ours.Select(o =>
        {
            var name = golferMap.TryGetValue(o.Id, out var golfer) ? golfer.FullName.ToUpperInvariant() : o.Id.ToString()[..8];
            var s = o.Stats;
            var money = Formatters.Money(s?.Earnings ?? 0m);
            var cells = wide
                ? new[]
                {
                    o.Rank, name, (s?.Points ?? 0).ToString(), (s?.EventsPlayed ?? 0).ToString(), (s?.CutsMade ?? 0).ToString(),
                    (s?.Wins ?? 0).ToString(), (s?.MajorWins ?? 0).ToString(), (s?.Top10s ?? 0).ToString(), money
                }
                : new[] { o.Rank, name, (s?.Points ?? 0).ToString(), (s?.Wins ?? 0).ToString(), money };
            return new TableRow(cells, o.Id);
        }).ToArray();

        var table = GetOursTableBounds(bounds);
        _oursTable.Draw(ui, table, headers, widths, rows);

        if (ours.Count == 0)
        {
            ui.DrawText(ui.FitText("NO SIGNED GOLFERS YET - SIGN SOME IN THE MARKET", table.Width - 16, 1),
                new Vector2(table.X + 8, table.Y + UiToolkit.TableHeaderHeight + 8), Theme.TextMuted, 1);
            return;
        }

        var visible = TableScroller.VisibleRows(table);
        var summaryY = ours.Count > visible ? table.Bottom + 4 + TableScroller.HintHeight : table.Bottom + 4;

        var stats = ours.Where(o => o.Stats is not null).Select(o => o.Stats!).ToList();
        var summary = $"TOTAL: {ours.Count} GOLFER{(ours.Count == 1 ? "" : "S")}  {stats.Sum(s => s.Points)} PTS  " +
                      $"{stats.Sum(s => s.Wins)} WINS  {Formatters.Money(stats.Sum(s => s.Earnings))}";
        ui.DrawText(ui.FitText(summary, table.Width - 8, 1), new Vector2(table.X + 4, summaryY), Theme.AccentHighlight, 1);
    }

    /// <summary>The full standings, on the left at their natural width; they only shrink on very narrow screens.</summary>
    private static Rectangle GetTableBounds(Rectangle bounds)
    {
        var inner = bounds.Width - 32;
        var width = Math.Min(MainWidths.Sum(), inner - Gap - MinOursWidth);
        return new Rectangle(bounds.X + 16, bounds.Y + 52, width, bounds.Height - 68 - TableScroller.HintHeight);
    }

    /// <summary>The space to the right of the full standings for the brand's own golfers.</summary>
    private static Rectangle GetOursArea(Rectangle bounds)
    {
        var main = GetTableBounds(bounds);
        var x = main.Right + Gap;
        return new Rectangle(x, main.Y, bounds.Right - 16 - x, bounds.Bottom - 16 - main.Y);
    }

    private static Rectangle GetOursTableBounds(Rectangle bounds)
    {
        var area = GetOursArea(bounds);
        var rowsHeight = area.Height - OursTitleHeight - OursSummaryHeight - TableScroller.HintHeight;
        return new Rectangle(area.X, area.Y + OursTitleHeight, area.Width, rowsHeight);
    }
}
