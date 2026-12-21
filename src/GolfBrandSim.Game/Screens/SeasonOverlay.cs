using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Simulation;
using GolfBrandSim.Game.App;
using GolfBrandSim.Game.UI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace GolfBrandSim.Game.Screens;

/// <summary>
/// The window between seasons: first how the finished season went, with the button that starts the next one, then the
/// news from the off-season. Nobody wins or loses here; the game goes on for as long as the player likes.
/// </summary>
public sealed class SeasonOverlay
{
    private const int LineHeight = 22;

    private readonly Hotspots _hot = new();
    private OffSeasonNews? _news;
    private Action? _startSeason;

    public bool IsOpen { get; private set; }

    public void OpenReview(Action startSeason)
    {
        _news = null;
        _startSeason = startSeason;
        IsOpen = true;
    }

    public void OpenNews(OffSeasonNews news)
    {
        _news = news;
        IsOpen = true;
    }

    public void HandleInput(InputState input)
    {
        if (input.IsNewKeyPress(Keys.Escape))
        {
            IsOpen = false;
            return;
        }

        _hot.Handle(input);
    }

    public static Rectangle PanelBounds(Rectangle frame)
    {
        var height = Math.Min(620, frame.Height - 60);
        var width = Math.Min(920, frame.Width - 80);
        return new Rectangle((frame.Width - width) / 2, (frame.Height - height) / 2, width, height);
    }

    /// <summary>The main button; public so tests can click it.</summary>
    public static Rectangle MainButton(Rectangle frame)
    {
        var panel = PanelBounds(frame);
        return new Rectangle(panel.Right - 24 - 340, panel.Bottom - 64, 340, 44);
    }

    public void Draw(UiContext ui, GameState state)
    {
        _hot.Clear();
        var frame = ui.ViewportBounds;
        ui.FillRectangle(frame, Color.Black * 0.6f);
        var panel = PanelBounds(frame);
        if (_news is { } news)
            DrawNews(ui, panel, news);
        else
            DrawReview(ui, panel, state);
    }

    private void DrawReview(UiContext ui, Rectangle panel, GameState state)
    {
        var record = SeasonRollover.Summarize(state);
        UiToolkit.DrawPanel(ui, panel, $"{record.Year} SEASON REVIEW");
        var x = panel.X + 24;
        var y = panel.Y + 58;

        ui.DrawText("TOUR CHAMPION", new Vector2(x, y), Theme.TextMuted, 1);
        ui.DrawText(ui.FitText($"{record.ChampionName.ToUpperInvariant()} - {record.ChampionPoints} POINTS", panel.Width - 48, 2),
            new Vector2(x, y + 20), Theme.AccentHighlight, 2);
        y += 62;

        var strip = new Rectangle(x, y, panel.Width - 48, 100);
        UiToolkit.DrawSummaryCard(ui, UiToolkit.CardSlot(strip, 4, 0), "CASH THIS SEASON", Signed(record.CashChange), $"NOW {Formatters.Money(state.PlayerBrand.CashBalance)}");
        UiToolkit.DrawSummaryCard(ui, UiToolkit.CardSlot(strip, 4, 1), "WINS", record.BrandWins.ToString(), $"{record.BrandMajors} IN MAJORS");
        UiToolkit.DrawSummaryCard(ui, UiToolkit.CardSlot(strip, 4, 2), "TOP TENS", record.BrandTopTens.ToString(), "BY YOUR GOLFERS");
        UiToolkit.DrawSummaryCard(ui, UiToolkit.CardSlot(strip, 4, 3), "BRAND VALUE", Formatters.Money(record.BrandValue), "INCLUDES FAME");
        y = strip.Bottom + 20;

        ui.DrawText("PAST SEASONS", new Vector2(x, y), Theme.TextMuted, 1);
        y += 24;
        var button = MainButton(ui.ViewportBounds);
        var room = Math.Max(1, (button.Y - 40 - y - UiToolkit.TableHeaderHeight) / UiToolkit.TableRowHeight);
        var past = state.History.Reverse().Take(room)
            .Select(r => new[]
            {
                r.Year.ToString(), r.ChampionName.ToUpperInvariant(), r.BrandWins.ToString(), r.BrandTopTens.ToString(),
                Signed(r.CashChange), Formatters.Money(r.BrandValue)
            })
            .ToList();
        if (past.Count == 0)
        {
            ui.DrawText("THIS WAS YOUR FIRST SEASON.", new Vector2(x, y), Theme.TextPrimary, 1);
        }
        else
        {
            var widths = new[] { 70, 280, 80, 110, 150, 150 };
            DrawRow(ui, x, y, panel.Width - 48, widths, ["YEAR", "TOUR CHAMPION", "WINS", "TOP TENS", "CASH", "VALUE"], Theme.TextMuted);
            foreach (var row in past)
                DrawRow(ui, x, y += LineHeight, panel.Width - 48, widths, row, Theme.TextPrimary);
        }

        ui.DrawText("YOUR DESIGNS, RESEARCH, SKINS AND RUNNING DEALS CARRY ON. GOLFERS GET A YEAR OLDER.",
            new Vector2(x, button.Y - 30), Theme.TextMuted, 1);
        Button(ui, button, $"START {record.Year + 1} SEASON", true, () => _startSeason?.Invoke());
        Button(ui, new Rectangle(x, button.Y, 260, button.Height), "LOOK AROUND FIRST", false, () => IsOpen = false);
    }

    private void DrawNews(UiContext ui, Rectangle panel, OffSeasonNews news)
    {
        UiToolkit.DrawPanel(ui, panel, $"{news.NewYear} SEASON - OFF-SEASON NEWS");
        var x = panel.X + 24;
        var y = panel.Y + 58;
        var button = MainButton(ui.ViewportBounds);
        var bottom = button.Y - 16;

        void Line(string text, Color color)
        {
            if (y + LineHeight > bottom) return;
            ui.DrawText(ui.FitText(text, panel.Width - 48), new Vector2(x, y), color, 1);
            y += LineHeight;
        }

        Line("YOUR GOLFERS", Theme.TextMuted);
        foreach (var golfer in news.LostToRetirement)
            Line($"{golfer.FullName.ToUpperInvariant()} {Departure(golfer)}. THEIR DEAL WITH YOU IS OVER.", Theme.Negative);
        foreach (var (before, after) in news.YourGolfers.OrderByDescending(g => g.After.Overall - g.Before.Overall))
        {
            var change = after.Overall - before.Overall;
            var text = change == 0 ? "NO CHANGE" : change > 0 ? $"UP {change}" : $"DOWN {-change}";
            Line($"{after.FullName.ToUpperInvariant()}, {after.Age}: RATED {after.Overall} ({text})",
                change > 0 ? Theme.Positive : change < 0 ? Theme.Negative : Theme.TextPrimary);
        }

        if (news.LostToRetirement.Count + news.YourGolfers.Count == 0)
            Line("NO DEALS CARRIED OVER. THE MARKET IS OPEN.", Theme.TextPrimary);

        y += 14;
        Line("AROUND THE TOUR", Theme.TextMuted);
        foreach (var golfer in news.OtherRetirements.Take(8))
            Line($"{golfer.FullName.ToUpperInvariant()} {Departure(golfer)}", Theme.TextPrimary);
        Line(news.Rookies switch
        {
            0 => "NOBODY LEFT THE TOUR THIS WINTER",
            1 => "1 ROOKIE JOINS THE TOUR",
            _ => $"{news.Rookies} ROOKIES JOIN THE TOUR"
        }, Theme.TextPrimary);

        Button(ui, button, "CONTINUE", true, () => IsOpen = false);
    }

    /// <summary>Veterans retire; younger golfers who couldn't keep up lose their place.</summary>
    private static string Departure(Golfer golfer) =>
        golfer.Age >= GolferDevelopment.DeclineAge ? $"RETIRED AT {golfer.Age}" : $"LOST THEIR TOUR PLACE AT {golfer.Age}";

    private static void DrawRow(UiContext ui, int x, int y, int width, int[] widths, string[] cells, Color color)
    {
        var scale = width / (float)widths.Sum();
        var at = (float)x;
        for (var i = 0; i < cells.Length; i++)
        {
            var cell = (int)(widths[i] * scale);
            ui.DrawText(ui.FitText(cells[i], cell - 8), new Vector2(at, y), color, 1);
            at += cell;
        }
    }

    private void Button(UiContext ui, Rectangle bounds, string label, bool primary, Action click)
    {
        var hovered = _hot.IsHovered(bounds);
        ui.FillRectangle(bounds, hovered ? Theme.AccentHighlight : primary ? Theme.Accent : Theme.PanelRaised);
        ui.DrawBorder(bounds, hovered || primary ? Theme.AccentHighlight : Theme.PanelBorder, 2);
        ui.DrawCenteredText(label, bounds, hovered || primary ? Theme.Header : Theme.TextPrimary, 2);
        _hot.Click(bounds, click);
    }

    private static string Signed(decimal amount) => $"{(amount >= 0 ? "+" : "-")}{Formatters.Money(Math.Abs(amount))}";
}
