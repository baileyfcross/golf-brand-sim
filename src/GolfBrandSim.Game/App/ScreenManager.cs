using GolfBrandSim.Core.Simulation;
using GolfBrandSim.Game.Screens;
using GolfBrandSim.Game.UI;
using Microsoft.Xna.Framework;

namespace GolfBrandSim.Game.App;

public sealed class ScreenManager
{
    private readonly IReadOnlyList<IScreen> _screens;
    private readonly Action? _onWeekAdvanced;
    private readonly Action? _onReturnToMainMenu;
    private int _selectedIndex;
    private int _hoveredTabIndex = -1;
    private bool _advanceButtonHovered;
    private bool _mainMenuButtonHovered;
    private Rectangle[] _tabRects = [];
    private int _tabTextScale = 2;

    public ScreenManager(GameSession session, Action? onWeekAdvanced = null, Action? onReturnToMainMenu = null)
    {
        Session = session;
        _onWeekAdvanced = onWeekAdvanced;
        _onReturnToMainMenu = onReturnToMainMenu;
        _screens =
        [
            new DashboardScreen(),
            new GolfersScreen(),
            new ContractsScreen(),
            new StandingsScreen(),
            new CalendarScreen(),
            new TournamentResultsScreen(),
            new FinanceScreen(),
            new ProductManagementScreen(),
            new ResearchScreen(),
            new SponsorshipMarketScreen()
        ];
    }

    public GameSession Session { get; }

    private IScreen ActiveScreen => _screens[_selectedIndex];

    public void Update(InputState input, Rectangle viewportBounds)
    {
        var contentBounds = GetContentBounds(viewportBounds);
        var advanceButtonBounds = GetAdvanceButtonBounds(viewportBounds);
        var mainMenuButtonBounds = GetMainMenuButtonBounds(viewportBounds);

        _hoveredTabIndex = Array.FindIndex(_tabRects, rect => rect.Contains(input.MousePosition));
        _advanceButtonHovered = advanceButtonBounds.Contains(input.MousePosition);
        _mainMenuButtonHovered = mainMenuButtonBounds.Contains(input.MousePosition);

        if (input.IsNewLeftClick() && _hoveredTabIndex >= 0)
        {
            _selectedIndex = _hoveredTabIndex;
        }

        if (input.IsNewLeftClick() && _advanceButtonHovered && Session.CanAdvanceWeek)
        {
            Session.AdvanceWeek();
            _selectedIndex = 3;
            _onWeekAdvanced?.Invoke();
        }

        if (input.IsNewLeftClick() && _mainMenuButtonHovered)
        {
            _onReturnToMainMenu?.Invoke();
            return;
        }

        ActiveScreen.HandleInput(input, Session, contentBounds);
    }

    public void Draw(UiContext ui)
    {
        var frame = ui.ViewportBounds;
        var contentBounds = GetContentBounds(frame);

        DrawHeader(ui, frame);
        DrawTabs(ui, GetTabStripBounds(frame));
        ActiveScreen.Draw(ui, Session, contentBounds);
        DrawFooter(ui, frame);
    }

    private void DrawHeader(UiContext ui, Rectangle frame)
    {
        ui.FillRectangle(new Rectangle(0, 0, frame.Width, 74), Theme.Header);
        ui.DrawText("GOLF BRAND SIM", new Vector2(40, 14), Theme.TextPrimary, 3);

        var weekText = Session.State.IsSeasonComplete
            ? $"SEASON COMPLETE - YOU FINISHED {Formatters.Ordinal(BrandValueService.PlayerRank(Session.State))}"
            : $"{Formatters.WeekLabel(Session.State.CurrentWeekNumber)}  {Session.State.NextTournament?.Name}";

        ui.DrawText(weekText, new Vector2(frame.Width - ui.MeasureText(weekText, 2).X - 40, 25), Theme.TextMuted, 2);
    }

    private void DrawTabs(UiContext ui, Rectangle bounds)
    {
        LayoutTabs(ui, bounds);
        for (var index = 0; index < _screens.Count; index++)
        {
            var tabBounds = _tabRects[index];
            var active = index == _selectedIndex;
            var hovered = index == _hoveredTabIndex;
            var tabColor = active ? Theme.Accent : hovered ? Theme.HighlightRow : Theme.PanelRaised;
            ui.FillRectangle(tabBounds, tabColor);
            ui.DrawBorder(tabBounds, active ? Theme.AccentHighlight : Theme.PanelBorder, 2);
            ui.DrawCenteredText(_screens[index].TabLabel, tabBounds, active ? Theme.Header : Theme.TextPrimary, _tabTextScale);
        }
    }

    /// <summary>
    /// Gives each tab its label width plus an equal share of the spare room, so long labels like
    /// DASHBOARD fit. Drops to the small font for every tab if the labels can't fit at body size.
    /// </summary>
    private void LayoutTabs(UiContext ui, Rectangle bounds)
    {
        const int gap = 6;
        const int padding = 16;
        var available = bounds.Width - gap * (_screens.Count - 1);

        _tabTextScale = 2;
        var widths = _screens.Select(screen => ui.MeasureText(screen.TabLabel, 2).X + padding).ToArray();
        if (widths.Sum() > available)
        {
            _tabTextScale = 1;
            widths = _screens.Select(screen => ui.MeasureText(screen.TabLabel, 1).X + padding).ToArray();
        }

        var spare = Math.Max(0, available - widths.Sum()) / _screens.Count;
        _tabRects = new Rectangle[_screens.Count];
        var x = bounds.X;
        for (var index = 0; index < _screens.Count; index++)
        {
            _tabRects[index] = new Rectangle(x, bounds.Y, widths[index] + spare, bounds.Height);
            x += widths[index] + spare + gap;
        }
    }

    private void DrawFooter(UiContext ui, Rectangle frame)
    {
        var footerBounds = new Rectangle(40, frame.Height - 46, frame.Width - 80, 28);
        // An unanswered rival bid costs the player a golfer on advance, so it replaces the usual hint.
        var bids = Session.State.RivalBids;
        var footerText = bids.Count switch
        {
            0 => "CLICK TABS TO NAVIGATE. USE ADVANCE WEEK OR MAIN MENU BUTTONS.",
            1 => $"RIVAL BID FOR {GolferName(bids[0].GolferId)} - ANSWER IN THE MARKET OR LOSE THEM WHEN YOU ADVANCE",
            _ => $"{bids.Count} RIVAL BIDS FOR YOUR GOLFERS - ANSWER IN THE MARKET OR LOSE THEM WHEN YOU ADVANCE"
        };
        var footerWidth = GetMainMenuButtonBounds(frame).X - footerBounds.X - 16;
        ui.DrawText(ui.FitText(footerText, footerWidth), new Vector2(footerBounds.X, footerBounds.Y + 8), bids.Count > 0 ? Theme.Negative : Theme.TextMuted, 1);

        var menuBounds = GetMainMenuButtonBounds(frame);
        ui.FillRectangle(menuBounds, _mainMenuButtonHovered ? Theme.HighlightRow : Theme.PanelRaised);
        ui.DrawBorder(menuBounds, Theme.PanelBorder, 2);
        ui.DrawCenteredText("MAIN MENU", menuBounds, Theme.TextPrimary, 2);

        var advanceBounds = GetAdvanceButtonBounds(frame);
        ui.FillRectangle(advanceBounds, _advanceButtonHovered ? Theme.AccentHighlight : Theme.Accent);
        ui.DrawBorder(advanceBounds, Theme.PanelBorder, 2);
        ui.DrawCenteredText(Session.CanAdvanceWeek ? "ADVANCE WEEK" : "SEASON COMPLETE", advanceBounds, Theme.Header, 2);
    }

    private string GolferName(Guid golferId) =>
        Session.State.Golfers.FirstOrDefault(g => g.Id == golferId)?.FullName.ToUpperInvariant() ?? "A GOLFER";

    private static Rectangle GetTabStripBounds(Rectangle frame)
    {
        return new Rectangle(40, 86, frame.Width - 80, 36);
    }

    private static Rectangle GetContentBounds(Rectangle frame)
    {
        return new Rectangle(40, 130, frame.Width - 80, frame.Height - 180);
    }

    private static Rectangle GetAdvanceButtonBounds(Rectangle frame)
    {
        return new Rectangle(frame.Width - 290, frame.Height - 54, 250, 34);
    }

    private static Rectangle GetMainMenuButtonBounds(Rectangle frame)
    {
        return new Rectangle(frame.Width - 480, frame.Height - 54, 180, 34);
    }
}