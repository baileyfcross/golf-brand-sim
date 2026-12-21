using GolfBrandSim.Core.Design;
using GolfBrandSim.Core.Domain;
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
    private readonly SkinVaultOverlay _vault = new();
    private bool _packsButtonHovered;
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
        // The skin vault sits over everything and takes all input while open.
        if (_vault.IsOpen)
        {
            _vault.HandleInput(input, Session);
            return;
        }

        var contentBounds = GetContentBounds(viewportBounds);
        var advanceButtonBounds = GetAdvanceButtonBounds(viewportBounds);
        var mainMenuButtonBounds = GetMainMenuButtonBounds(viewportBounds);
        _packsButtonHovered = GetPacksButtonBounds().Contains(input.MousePosition);
        if (input.IsNewLeftClick() && _packsButtonHovered)
        {
            _vault.Open();
            return;
        }

        _hoveredTabIndex = Array.FindIndex(_tabRects, rect => rect.Contains(input.MousePosition));
        _advanceButtonHovered = advanceButtonBounds.Contains(input.MousePosition);
        _mainMenuButtonHovered = mainMenuButtonBounds.Contains(input.MousePosition);

        if (input.IsNewLeftClick() && _hoveredTabIndex >= 0)
        {
            _selectedIndex = _hoveredTabIndex;
        }

        if (input.IsNewLeftClick() && _advanceButtonHovered && Session.CanAdvanceWeek)
        {
            var cashBefore = Session.State.PlayerBrand.CashBalance;
            var result = Session.AdvanceWeek();
            _selectedIndex = 3;
            PlayWeekEffects(result, cashBefore, viewportBounds, advanceButtonBounds);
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
        if (_vault.IsOpen)
            _vault.Draw(ui, Session);
    }

    /// <summary>The week's news, with feeling: cash floats up, wins rain confetti, losses shake the screen.</summary>
    private void PlayWeekEffects(WeekSimulationResult result, decimal cashBefore, Rectangle screen, Rectangle advanceButton)
    {
        var fx = Fx.Instance;
        var state = Session.State;
        var brand = state.PlayerBrand;
        var delta = brand.CashBalance - cashBefore;
        var anchor = new Vector2(advanceButton.Center.X, advanceButton.Y - 24);
        fx.Float($"{(delta >= 0 ? "+" : "-")}{Formatters.Money(Math.Abs(delta))} THIS WEEK", anchor, delta >= 0 ? Theme.Positive : Theme.Negative, 0.8f);
        fx.Burst(anchor, delta >= 0 ? Theme.Positive : Theme.Negative, 24, 220, 4);

        var tournament = result.TournamentResult.Tournament;
        var ours = brand.Contracts.Where(c => c.IsActiveForWeek(result.WeekNumber)).Select(c => c.GolferId).ToHashSet();
        var winner = result.TournamentResult.Winner.Golfer;
        var gold = new Color(255, 196, 60);

        // Fan points fly up from the vault button.
        var points = result.TournamentResult.Standings.Where(s => ours.Contains(s.Golfer.Id))
            .Sum(s => SkinCatalog.FanPointsFor(s, tournament.IsMajor));
        if (points > 0)
        {
            var vault = GetPacksButtonBounds();
            fx.Float($"+{points} FAN PTS", new Vector2(vault.Center.X, vault.Bottom + 40), Theme.AccentHighlight, 0.8f);
            fx.Burst(vault.Center.ToVector2(), Theme.AccentHighlight, Math.Min(80, 10 + points / 3), 260, 4);
        }

        if (ours.Contains(winner.Id))
        {
            fx.Confetti(screen, tournament.IsMajor ? 320 : 200);
            fx.Shake(tournament.IsMajor ? 16 : 10);
            fx.Flash(gold, 0.35f);
            fx.Announce(tournament.IsMajor ? "MAJOR CHAMPION!" : "YOUR GOLFER WON!", gold,
                $"{winner.FullName.ToUpperInvariant()} - {tournament.Name.ToUpperInvariant()}  +{points} FAN POINTS",
                2.6f);
        }
        else
        {
            var top10 = result.TournamentResult.Standings.Count(s => s.Place <= 10 && ours.Contains(s.Golfer.Id));
            var news = top10 > 0 ? $"{top10} OF YOUR GOLFERS IN THE TOP 10" : $"{winner.FullName.ToUpperInvariant()} WON THE {tournament.Name.ToUpperInvariant()}";
            fx.Announce($"WEEK {result.WeekNumber} COMPLETE", Theme.Accent, points > 0 ? $"{news}  +{points} FAN POINTS" : news, 1.5f);
        }

        foreach (var notice in state.Notices)
        {
            if (notice.StartsWith("RESEARCH COMPLETE: ", StringComparison.Ordinal))
            {
                fx.Announce("RESEARCH COMPLETE", Theme.Positive, notice["RESEARCH COMPLETE: ".Length..], 1.8f);
            }
            else if (notice.Contains("AWAY FROM YOU", StringComparison.Ordinal))
            {
                fx.Shake(8);
                fx.Flash(Theme.Negative, 0.3f);
                fx.Announce("GOLFER LOST", Theme.Negative, notice, 2.2f);
            }
        }

        if (state.IsSeasonComplete)
        {
            var rank = BrandValueService.PlayerRank(state);
            fx.Confetti(screen, rank == 1 ? 400 : 120);
            fx.Announce(rank == 1 ? "CHAMPION BRAND!" : "SEASON COMPLETE", gold, $"YOU FINISHED {Formatters.Ordinal(rank)}", 3f);
        }
    }

    private static Rectangle GetPacksButtonBounds() => new(600, 18, 180, 38);

    private void DrawHeader(UiContext ui, Rectangle frame)
    {
        ui.FillRectangle(new Rectangle(0, 0, frame.Width, 74), Theme.Header);
        ui.DrawText("GOLF BRAND SIM", new Vector2(40, 14), Theme.TextPrimary, 3);

        var weekText = Session.State.IsSeasonComplete
            ? $"SEASON COMPLETE - YOU FINISHED {Formatters.Ordinal(BrandValueService.PlayerRank(Session.State))}"
            : $"{Formatters.WeekLabel(Session.State.CurrentWeekNumber)}  {Session.State.NextTournament?.Name}";

        ui.DrawText(weekText, new Vector2(frame.Width - ui.MeasureText(weekText, 2).X - 40, 25), Theme.TextMuted, 2);

        // Cash glides to its new value, green while rising and red while falling.
        var fx = Fx.Instance;
        var brand = Session.State.PlayerBrand;
        var shown = fx.Counter("cash", (float)brand.CashBalance);
        var trend = fx.CounterTrend("cash");
        ui.DrawText("CASH", new Vector2(380, 12), Theme.TextMuted, 1);
        ui.DrawText(Formatters.Money((decimal)shown), new Vector2(380, 28), trend > 0 ? Theme.Positive : trend < 0 ? Theme.Negative : Theme.TextPrimary, 2);

        // Skin packs: glows and bounces while there are packs to open.
        var packs = GetPacksButtonBounds();
        var waiting = brand.Packs > 0;
        if (waiting)
            ui.FillRectangle(Grow(packs, 3 + (int)(4 * fx.Pulse(5))), Theme.AccentHighlight * 0.3f);
        ui.FillRectangle(packs, _packsButtonHovered ? Theme.AccentHighlight : waiting ? Theme.Accent : Theme.PanelRaised);
        ui.DrawBorder(packs, Theme.AccentHighlight, 2);
        ui.DrawCenteredText("SKIN VAULT", packs, waiting || _packsButtonHovered ? Theme.Header : Theme.TextPrimary, 2);
        var pointsText = $"{(int)fx.Counter("fanpoints", brand.FanPoints)} FAN POINTS";
        var pointsColor = brand.FanPoints >= SkinCatalog.PackPointCost ? Color.Lerp(Theme.AccentHighlight, Color.White, fx.Pulse(4)) : Theme.TextMuted;
        ui.DrawText(pointsText, new Vector2(packs.Center.X - ui.MeasureText(pointsText, 1).X / 2, packs.Bottom + 2), pointsColor, 1);
        if (waiting)
        {
            var bounce = (int)(MathF.Abs(MathF.Sin(fx.Time * 5)) * 5);
            var badge = new Rectangle(packs.Right - 14, packs.Y - 10 - bounce, 30, 24);
            ui.FillRectangle(badge, Theme.Negative);
            ui.DrawBorder(badge, Color.White, 1);
            ui.DrawCenteredText(brand.Packs.ToString(), badge, Color.White, 1);
        }
    }

    private static Rectangle Grow(Rectangle r, int by) => new(r.X - by, r.Y - by, r.Width + 2 * by, r.Height + 2 * by);

    private void DrawTabs(UiContext ui, Rectangle bounds)
    {
        LayoutTabs(ui, bounds);
        for (var index = 0; index < _screens.Count; index++)
        {
            var active = index == _selectedIndex;
            var hovered = index == _hoveredTabIndex;
            // Hovered tabs lift; the active tab has a pulsing glow underneath.
            var tabBounds = hovered && !active ? new Rectangle(_tabRects[index].X, _tabRects[index].Y - 3, _tabRects[index].Width, _tabRects[index].Height) : _tabRects[index];
            if (active)
                ui.FillRectangle(new Rectangle(tabBounds.X - 2, tabBounds.Bottom - 2, tabBounds.Width + 4, 5), Theme.AccentHighlight * (0.4f + 0.6f * Fx.Instance.Pulse(3)));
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

        // The advance button breathes and has a shine sweeping across it.
        var advanceBounds = GetAdvanceButtonBounds(frame);
        var fx = Fx.Instance;
        if (Session.CanAdvanceWeek)
            ui.FillRectangle(Grow(advanceBounds, 2 + (int)(4 * fx.Pulse(2.5f))), Theme.AccentHighlight * 0.22f);
        ui.FillRectangle(advanceBounds, _advanceButtonHovered ? Theme.AccentHighlight : Theme.Accent);
        if (Session.CanAdvanceWeek)
        {
            var sweep = advanceBounds.X + (int)((fx.Time * 220) % (advanceBounds.Width + 300)) - 40;
            if (sweep < advanceBounds.Right - 30)
                ui.DrawLine(new Vector2(Math.Max(advanceBounds.X, sweep), advanceBounds.Bottom - 2),
                    new Vector2(Math.Min(advanceBounds.Right, sweep + 24), advanceBounds.Y + 2), Color.White * 0.35f, 10);
        }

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
        // Ends 14px above the MAIN MENU / ADVANCE WEEK buttons so they never sit on the panel's edge.
        return new Rectangle(40, 130, frame.Width - 80, frame.Height - 196);
    }

    private static Rectangle GetAdvanceButtonBounds(Rectangle frame)
    {
        return new Rectangle(frame.Width - 290, frame.Height - 52, 250, 34);
    }

    private static Rectangle GetMainMenuButtonBounds(Rectangle frame)
    {
        return new Rectangle(frame.Width - 480, frame.Height - 52, 180, 34);
    }
}