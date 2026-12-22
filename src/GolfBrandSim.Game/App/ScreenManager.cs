using GolfBrandSim.Core.Design;
using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Simulation;
using GolfBrandSim.Game.Screens;
using GolfBrandSim.Game.UI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace GolfBrandSim.Game.App;

public sealed class ScreenManager
{
    private readonly IReadOnlyList<IScreen> _screens;
    private readonly SponsorshipMarketScreen _market;
    private readonly Action? _onWeekAdvanced;
    private int _selectedIndex;
    private int _hoveredTabIndex = -1;
    private bool _advanceButtonHovered;
    private Rectangle[] _tabRects = [];

    // The top tabs. A tab with one screen opens it; a tab with several opens a dropdown listing them.
    private readonly (string Label, int[] Screens)[] _tabs;
    private int _openTab = -1;
    private Rectangle[] _dropdownRects = [];
    private int _hoveredDropdownIndex = -1;
    private readonly SkinVaultOverlay _vault = new();
    private readonly SeasonOverlay _season = new();
    private readonly BankruptcyOverlay _bankruptcy;
    private bool _packsButtonHovered;
    private int _tabTextScale = 2;

    public ScreenManager(GameSession session, Action? onWeekAdvanced = null, Action? openMenu = null)
    {
        _bankruptcy = new BankruptcyOverlay(openMenu);
        if (session.State.IsBankrupt)
            _bankruptcy.Open();
        Session = session;
        _onWeekAdvanced = onWeekAdvanced;
        _market = new SponsorshipMarketScreen();
        _screens =
        [
            new DashboardScreen(OpenGolfer),
            new GolfersScreen(OpenGolfer),
            new ContractsScreen(OpenGolfer, () => _market!.Reset()),
            new StandingsScreen(OpenGolfer),
            new CalendarScreen(),
            new TournamentResultsScreen(OpenGolfer),
            new FinanceScreen(),
            new ProductManagementScreen(),
            new ResearchScreen(),
            _market
        ];

        _tabs =
        [
            ("DASHBOARD", [DashboardIndex]),
            ("MARKET", [MarketIndex]),
            ("GOLFERS", [1, 2]),
            ("TOUR", [StandingsIndex, 4, 5]),
            ("BUSINESS", [7, 8, 6])
        ];
    }

    private const int DashboardIndex = 0;
    private const int StandingsIndex = 3;
    private const int MarketIndex = 9;
    private const int DropdownRowHeight = 40;

    /// <summary>Clicking a golfer anywhere opens them in the market.</summary>
    private void OpenGolfer(Guid golferId)
    {
        _selectedIndex = MarketIndex;
        _openTab = -1;
        _market.FocusGolfer(Session, golferId);
    }

    private void SelectScreen(int index)
    {
        _selectedIndex = index;
        _openTab = -1;
        if (index == MarketIndex)
            _market.ClearFocus();
    }

    public GameSession Session { get; }

    private IScreen ActiveScreen => _screens[_selectedIndex];

    /// <summary>The skin vault, season review, bankruptcy notice or a tab dropdown is open; Esc closes that instead of pausing.</summary>
    public bool HasOpenWindow => _vault.IsOpen || _season.IsOpen || _bankruptcy.IsOpen || _openTab >= 0;

    public void Update(InputState input, Rectangle viewportBounds)
    {
        // The skin vault sits over everything and takes all input while open.
        if (_vault.IsOpen)
        {
            _vault.HandleInput(input, Session);
            return;
        }

        if (_bankruptcy.IsOpen)
        {
            _bankruptcy.HandleInput(input);
            return;
        }

        if (_season.IsOpen)
        {
            _season.HandleInput(input);
            return;
        }

        var contentBounds = GetContentBounds(viewportBounds);
        var advanceButtonBounds = GetAdvanceButtonBounds(viewportBounds);
        _hoveredTabIndex = Array.FindIndex(_tabRects, rect => rect.Contains(input.MousePosition));
        _hoveredDropdownIndex = _openTab >= 0 ? Array.FindIndex(_dropdownRects, rect => rect.Contains(input.MousePosition)) : -1;

        // An open dropdown takes the next click: a screen in it, its own tab (to close it), or anywhere else to close it.
        // Esc closes it too.
        if (_openTab >= 0)
        {
            if (input.IsNewKeyPress(Keys.Escape))
            {
                _openTab = -1;
                return;
            }

            if (!input.IsNewLeftClick())
                return;

            if (_hoveredDropdownIndex >= 0)
                SelectScreen(_tabs[_openTab].Screens[_hoveredDropdownIndex]);
            else if (_hoveredTabIndex >= 0 && _hoveredTabIndex != _openTab)
                ClickTab(_hoveredTabIndex);
            else
                _openTab = -1;
            return;
        }

        _packsButtonHovered = GetPacksButtonBounds().Contains(input.MousePosition);
        if (input.IsNewLeftClick() && _packsButtonHovered)
        {
            _vault.Open();
            return;
        }

        _advanceButtonHovered = advanceButtonBounds.Contains(input.MousePosition);

        if (input.IsNewLeftClick() && _hoveredTabIndex >= 0)
        {
            ClickTab(_hoveredTabIndex);
            return;
        }

        if (input.IsNewLeftClick() && _advanceButtonHovered && Session.CanAdvanceWeek)
        {
            var cashBefore = Session.State.PlayerBrand.CashBalance;
            var result = Session.AdvanceWeek();
            SelectScreen(StandingsIndex);
            PlayWeekEffects(result, cashBefore, viewportBounds, advanceButtonBounds);
            _onWeekAdvanced?.Invoke();
            if (Session.State.IsBankrupt)
                _bankruptcy.Open();
            else if (Session.State.IsSeasonComplete)
                _season.OpenReview(StartNextSeason);
            return;
        }

        if (input.IsNewLeftClick() && _advanceButtonHovered && Session.State.IsBankrupt)
        {
            _bankruptcy.Open();
            return;
        }

        if (input.IsNewLeftClick() && _advanceButtonHovered && Session.State.IsSeasonComplete)
        {
            _season.OpenReview(StartNextSeason);
            return;
        }

        ActiveScreen.HandleInput(input, Session, contentBounds);
    }

    private void StartNextSeason()
    {
        // The button can only be pressed once, but a second start must never be possible.
        if (!Session.State.IsSeasonComplete || Session.State.IsBankrupt)
            return;

        var news = Session.StartNextSeason();
        _market.Reset();
        SelectScreen(DashboardIndex);
        _season.OpenNews(news);
        _onWeekAdvanced?.Invoke();
    }

    public void Draw(UiContext ui)
    {
        var frame = ui.ViewportBounds;
        var contentBounds = GetContentBounds(frame);

        DrawHeader(ui, frame);
        DrawTabs(ui, GetTabStripBounds(frame));
        ActiveScreen.Draw(ui, Session, contentBounds);
        DrawFooter(ui, frame);
        DrawDropdown(ui);
        if (_vault.IsOpen)
            _vault.Draw(ui, Session);
        else if (_bankruptcy.IsOpen)
            _bankruptcy.Draw(ui, Session.State);
        else if (_season.IsOpen)
            _season.Draw(ui, Session.State);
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

        // The first week below zero starts the countdown, so make sure it is noticed.
        if (brand.WeeksOverdrawn == 1)
        {
            fx.Shake(8);
            fx.Announce("CASH BELOW ZERO", Theme.Negative, $"GET BACK ABOVE ZERO WITHIN {BankService.WeeksToRecover - 1} WEEKS OR THE BRAND GOES BANKRUPT", 2.6f);
        }

        if (state.IsSeasonComplete && !state.IsBankrupt)
        {
            fx.Confetti(screen, 160);
        }
    }

    private static Rectangle GetPacksButtonBounds() => new(600, 18, 180, 38);

    private void DrawHeader(UiContext ui, Rectangle frame)
    {
        ui.FillRectangle(new Rectangle(0, 0, frame.Width, 74), Theme.Header);
        ui.DrawText("GOLF BRAND SIM", new Vector2(40, 14), Theme.TextPrimary, 3);

        var weekText = Session.State.IsSeasonComplete
            ? $"{Session.State.SeasonSchedule.Year} SEASON COMPLETE"
            : $"{Session.State.SeasonSchedule.Year} {Formatters.WeekLabel(Session.State.CurrentWeekNumber)}  {Session.State.NextTournament?.Name}";

        ui.DrawText(weekText, new Vector2(frame.Width - ui.MeasureText(weekText, 2).X - 40, 25), Theme.TextMuted, 2);

        // Cash glides to its new value, green while rising and red while falling.
        var fx = Fx.Instance;
        var brand = Session.State.PlayerBrand;
        var shown = fx.Counter("cash", (float)brand.CashBalance);
        var trend = fx.CounterTrend("cash");
        ui.DrawText("CASH", new Vector2(380, 12), Theme.TextMuted, 1);
        ui.DrawText(Formatters.Money((decimal)shown), new Vector2(380, 28), trend > 0 ? Theme.Positive : trend < 0 ? Theme.Negative : Theme.TextPrimary, 2);

        if (!Session.State.IsBankrupt && (brand.CashBalance < 0m || brand.WeeksOverdrawn > 0))
        {
            var left = BankService.WeeksToRecover - brand.WeeksOverdrawn;
            ui.DrawText($"{left} WK{(left == 1 ? "" : "S")} TO BANKRUPTCY", new Vector2(380, 54), Theme.Negative, 1);
        }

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

    private void ClickTab(int tab)
    {
        var screens = _tabs[tab].Screens;
        if (screens.Length == 1)
            SelectScreen(screens[0]);
        else
            _openTab = _openTab == tab ? -1 : tab;
    }

    private bool IsActive(int tab) => _tabs[tab].Screens.Contains(_selectedIndex);

    /// <summary>A group tab shows the screen you are on, e.g. "TOUR: STANDINGS", so you can see where you are.</summary>
    private string TabText(int tab)
    {
        var (label, screens) = _tabs[tab];
        if (screens.Length == 1)
            return _screens[screens[0]].TabLabel;
        var current = _screens[_selectedIndex].TabLabel;
        return IsActive(tab) && current != label ? $"{label}: {current}" : label;
    }

    private void DrawTabs(UiContext ui, Rectangle bounds)
    {
        LayoutTabs(ui, bounds);
        for (var index = 0; index < _tabs.Length; index++)
        {
            var active = IsActive(index);
            var open = index == _openTab;
            var hovered = index == _hoveredTabIndex || open;
            // Hovered tabs lift; the active tab has a pulsing glow underneath.
            var tabBounds = hovered && !active ? new Rectangle(_tabRects[index].X, _tabRects[index].Y - 3, _tabRects[index].Width, _tabRects[index].Height) : _tabRects[index];
            if (active)
                ui.FillRectangle(new Rectangle(tabBounds.X - 2, tabBounds.Bottom - 2, tabBounds.Width + 4, 5), Theme.AccentHighlight * (0.4f + 0.6f * Fx.Instance.Pulse(3)));
            var tabColor = active ? Theme.Accent : hovered ? Theme.HighlightRow : Theme.PanelRaised;
            ui.FillRectangle(tabBounds, tabColor);
            ui.DrawBorder(tabBounds, active || open ? Theme.AccentHighlight : Theme.PanelBorder, 2);

            var textColor = active ? Theme.Header : Theme.TextPrimary;
            if (_tabs[index].Screens.Length == 1)
            {
                ui.DrawCenteredText(TabText(index), tabBounds, textColor, _tabTextScale);
                continue;
            }

            // Group tabs leave room on the right for a small arrow showing they open a list.
            var textBounds = new Rectangle(tabBounds.X, tabBounds.Y, tabBounds.Width - ArrowRoom, tabBounds.Height);
            ui.DrawCenteredText(ui.FitText(TabText(index), textBounds.Width - 8, _tabTextScale), textBounds, textColor, _tabTextScale);
            DrawArrow(ui, new Point(tabBounds.Right - ArrowRoom / 2 - 2, tabBounds.Center.Y), open, textColor);
        }
    }

    private const int ArrowRoom = 22;

    /// <summary>A small triangle: pointing down when closed, up when the list is open.</summary>
    private static void DrawArrow(UiContext ui, Point centre, bool up, Color color)
    {
        const int rows = 5;
        for (var i = 0; i < rows; i++)
        {
            var half = up ? i : rows - 1 - i;
            ui.FillRectangle(new Rectangle(centre.X - half, centre.Y - rows / 2 + i, half * 2 + 1, 1), color);
        }
    }

    /// <summary>The open group's screens, listed under its tab, drawn over the page.</summary>
    private void DrawDropdown(UiContext ui)
    {
        if (_openTab < 0)
        {
            _dropdownRects = [];
            return;
        }

        var tab = _tabRects[_openTab];
        var screens = _tabs[_openTab].Screens;
        var width = Math.Max(tab.Width, screens.Max(s => ui.MeasureText(_screens[s].TabLabel, 2).X) + 48);
        var x = Math.Min(tab.X, ui.ViewportBounds.Right - 8 - width);
        _dropdownRects = screens
            .Select((_, i) => new Rectangle(x, tab.Bottom + 4 + i * DropdownRowHeight, width, DropdownRowHeight - 2))
            .ToArray();

        var frame = new Rectangle(x - 4, tab.Bottom, width + 8, screens.Length * DropdownRowHeight + 6);
        ui.FillRectangle(new Rectangle(frame.X + 6, frame.Y + 6, frame.Width, frame.Height), Color.Black * 0.35f);
        ui.FillRectangle(frame, Theme.Header);
        ui.DrawBorder(frame, Theme.AccentHighlight, 2);

        for (var i = 0; i < screens.Length; i++)
        {
            var rect = _dropdownRects[i];
            var current = screens[i] == _selectedIndex;
            var hovered = i == _hoveredDropdownIndex;
            ui.FillRectangle(rect, current ? Theme.Accent : hovered ? Theme.HighlightRow : Theme.PanelRaised);
            ui.DrawBorder(rect, hovered ? Theme.AccentHighlight : Theme.PanelBorder, 1);
            ui.DrawCenteredText(_screens[screens[i]].TabLabel, rect, current ? Theme.Header : Theme.TextPrimary, 2);
        }
    }

    /// <summary>
    /// Gives each tab its label width plus an equal share of the spare room. Drops to the small font
    /// for every tab if the labels can't fit at body size.
    /// </summary>
    private void LayoutTabs(UiContext ui, Rectangle bounds)
    {
        const int gap = 6;
        const int padding = 16;
        var available = bounds.Width - gap * (_tabs.Length - 1);

        int Width(int tab, int scale) =>
            ui.MeasureText(TabText(tab), scale).X + padding + (_tabs[tab].Screens.Length > 1 ? ArrowRoom : 0);

        _tabTextScale = 2;
        var widths = Enumerable.Range(0, _tabs.Length).Select(t => Width(t, 2)).ToArray();
        if (widths.Sum() > available)
        {
            _tabTextScale = 1;
            widths = Enumerable.Range(0, _tabs.Length).Select(t => Width(t, 1)).ToArray();
        }

        var spare = Math.Max(0, available - widths.Sum()) / _tabs.Length;
        _tabRects = new Rectangle[_tabs.Length];
        var x = bounds.X;
        for (var index = 0; index < _tabs.Length; index++)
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
            0 => "CLICK TABS TO NAVIGATE. CLICK A GOLFER TO OPEN THEM IN THE MARKET. ESC FOR THE PAUSE MENU.",
            1 => $"RIVAL BID FOR {GolferName(bids[0].GolferId)} - ANSWER IN THE MARKET OR LOSE THEM WHEN YOU ADVANCE",
            _ => $"{bids.Count} RIVAL BIDS FOR YOUR GOLFERS - ANSWER IN THE MARKET OR LOSE THEM WHEN YOU ADVANCE"
        };
        var footerWidth = GetAdvanceButtonBounds(frame).X - footerBounds.X - 16;
        ui.DrawText(ui.FitText(footerText, footerWidth), new Vector2(footerBounds.X, footerBounds.Y + 8), bids.Count > 0 ? Theme.Negative : Theme.TextMuted, 1);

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
        ui.DrawCenteredText(Session.CanAdvanceWeek ? "ADVANCE WEEK" : Session.State.IsBankrupt ? "BANKRUPT" : "NEXT SEASON", advanceBounds, Theme.Header, 2);
    }

    private string GolferName(Guid golferId) =>
        Session.State.Golfers.FirstOrDefault(g => g.Id == golferId)?.FullName.ToUpperInvariant() ?? "A GOLFER";

    private static Rectangle GetTabStripBounds(Rectangle frame)
    {
        return new Rectangle(40, 86, frame.Width - 80, 36);
    }

    private static Rectangle GetContentBounds(Rectangle frame)
    {
        // Ends 14px above the ADVANCE WEEK button so it never sits on the panel's edge.
        return new Rectangle(40, 130, frame.Width - 80, frame.Height - 196);
    }

    private static Rectangle GetAdvanceButtonBounds(Rectangle frame)
    {
        return new Rectangle(frame.Width - 290, frame.Height - 52, 250, 34);
    }
}