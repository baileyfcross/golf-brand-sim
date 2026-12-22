using GolfBrandSim.Core.Simulation;
using GolfBrandSim.Game.App;
using GolfBrandSim.Game.UI;
using Microsoft.Xna.Framework;

namespace GolfBrandSim.Game.Screens;

public sealed class CalendarScreen : IScreen
{
    public string TabLabel => "CALENDAR";

    private readonly SortableTable _table = new();
    private int _lastWeekShown = -1;

    public void HandleInput(InputState input, GameSession session, Rectangle bounds)
    {
        _table.HandleInput(input);
    }

    public void Draw(UiContext ui, GameSession session, Rectangle bounds)
    {
        UiToolkit.DrawPanel(ui, bounds, "SEASON SCHEDULE");

        var tournaments = session.State.SeasonSchedule.Tournaments;
        var currentIndex = Math.Clamp(session.State.CurrentWeekNumber - 1, 0, tournaments.Count - 1);
        var rows = tournaments
            .Select((tournament, index) => new TableRow(
            [
                Formatters.WeekLabel(tournament.WeekNumber),
                tournament.IsMajor ? "MAJOR" : "STANDARD",
                tournament.Name,
                tournament.VenueName,
                Formatters.Money(tournament.Purse),
                GetStatusLabel(tournament.WeekNumber, session)
            ], Highlight: index == currentIndex))
            .ToArray();

        // When a new week starts, scroll so this week's event is on screen.
        if (_lastWeekShown != session.State.CurrentWeekNumber)
        {
            _lastWeekShown = session.State.CurrentWeekNumber;
            _table.ScrollToHighlight();
        }

        _table.Draw(ui, GetTableBounds(bounds), ["WEEK", "TYPE", "TOURNAMENT", "VENUE", "PURSE", "STATUS"],
            [90, 120, 280, 260, 120, 120], rows);
    }

    private static Rectangle GetTableBounds(Rectangle bounds) =>
        new(bounds.X + 16, bounds.Y + 52, bounds.Width - 32, bounds.Height - 68 - TableScroller.HintHeight);

    private static string GetStatusLabel(int weekNumber, GameSession session)
    {
        if (session.State.IsSeasonComplete)
        {
            return "DONE";
        }

        if (weekNumber < session.State.CurrentWeekNumber)
        {
            return "DONE";
        }

        return weekNumber == session.State.CurrentWeekNumber ? "NEXT" : "UPCOMING";
    }
}