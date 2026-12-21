using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Enums;
using GolfBrandSim.Core.Simulation;
using GolfBrandSim.Game.App;
using GolfBrandSim.Game.UI;
using Microsoft.Xna.Framework;

namespace GolfBrandSim.Game.Screens;

/// <summary>
/// Free-agent list on the left; live contract talks with the selected golfer on the right.
/// All negotiation rules live in <see cref="Negotiation"/>; this screen only shows and drives them.
/// </summary>
public sealed class SponsorshipMarketScreen : IScreen
{
    private static readonly int[] ColumnWidths = [150, 47, 47, 47, 78, 68, 84, 139];
    private const int TableWidth = 660;
    private const int OfferRowHeight = 26;
    private const int LineHeight = 19;

    // Up to three seasons: long enough to lock in a young golfer, and to be stuck with a fading one.
    private const int MinDurationWeeks = 8;
    private const int MaxDurationWeeks = 3 * SeasonCalendar.WeeksPerSeason;
    private const int DefaultDurationWeeks = 24;

    private Guid? _selectedGolferId;
    private readonly SortableTable _table = new();

    // A golfer opened from another screen who isn't on the market (signed to you or a rival).
    private Golfer? _unlistedGolfer;
    private string _unlistedReason = string.Empty;

    private Negotiation? _negotiation;
    private Golfer? _blockedGolfer;
    private string _blockedReason = string.Empty;
    private string _feedback = string.Empty;

    private decimal _offerWeeklyRetainer;
    private decimal _offerSigningBonus;
    private decimal _offerShareRate;
    private int _offerDurationWeeks = DefaultDurationWeeks;

    public string TabLabel => "MARKET";

    public void HandleInput(InputState input, GameSession session, Rectangle bounds)
    {
        var available = GetAvailableGolfers(session);
        EnsureTalks(session, available);

        if (_table.HandleInput(input) is { } clickedId)
        {
            _selectedGolferId = clickedId;
            _unlistedGolfer = null;
            _feedback = string.Empty;
            EnsureTalks(session, available);
            return;
        }

        if (!input.IsNewLeftClick())
            return;

        var mouse = input.MousePosition;

        if (_negotiation is null || _unlistedGolfer is not null)
            return;

        var panel = GetTalksBounds(bounds);

        foreach (var field in Enum.GetValues<OfferField>())
        {
            for (var button = 0; button < 4; button++)
            {
                if (GetStepButtonBounds(panel, field, button).Contains(mouse))
                {
                    AdjustField(field, button);
                    return;
                }
            }
        }

        var negotiation = _negotiation;
        if (GetActionButtonBounds(panel, 0).Contains(mouse) && negotiation.Status == NegotiationStatus.Open)
        {
            var offer = new ContractOffer(Guid.NewGuid(), negotiation.Golfer.Id, _offerSigningBonus,
                _offerWeeklyRetainer, _offerShareRate, _offerDurationWeeks, session.State.CurrentWeekNumber);
            _feedback = session.TrySubmitOffer(negotiation, offer, out var problem) ? OutcomeText(negotiation) : problem;
            ReactToTalks(negotiation, mouse);
        }
        else if (GetActionButtonBounds(panel, 1).Contains(mouse) && negotiation.Counter is not null)
        {
            var wasOpen = negotiation.Status == NegotiationStatus.Open;
            _feedback = session.TryAcceptCounter(negotiation, out var problem) ? OutcomeText(negotiation) : problem;
            if (wasOpen) ReactToTalks(negotiation, mouse);
        }
        else if (GetActionButtonBounds(panel, 2).Contains(mouse) && negotiation.Counter is { } counter)
        {
            SetFields(counter);
            _feedback = "COUNTER COPIED - TWEAK IT AND SUBMIT";
        }
        else if (GetActionButtonBounds(panel, 3).Contains(mouse) && negotiation.Status == NegotiationStatus.Open)
        {
            if (negotiation.Kind == NegotiationKind.RivalMatch)
            {
                var name = negotiation.Golfer.FullName.ToUpperInvariant();
                _feedback = session.TryLetGolferGo(negotiation.Golfer.Id, out var problem) ? $"{name} HAS LEFT FOR A RIVAL" : problem;
            }
            else
            {
                SetFieldsToAsk(negotiation.Market);
                _feedback = string.Empty;
            }
        }
    }

    /// <summary>A signed deal gets confetti, a shake and a banner; a golfer walking out gets a red jolt.</summary>
    private static void ReactToTalks(Negotiation negotiation, Point at)
    {
        var fx = Fx.Instance;
        var name = negotiation.Golfer.FullName.ToUpperInvariant();
        switch (negotiation.Status)
        {
            case NegotiationStatus.Signed:
                fx.Burst(at.ToVector2(), Theme.AccentHighlight, 60, 420, 5);
                fx.Confetti(new Rectangle(0, 0, Math.Max(1280, at.X * 2), at.Y + 300), 140);
                fx.Shake(8);
                fx.Announce("DEAL SIGNED!", new Color(255, 196, 60), name, 1.8f);
                break;
            case NegotiationStatus.WalkedAway:
                fx.Shake(6);
                fx.Flash(Theme.Negative, 0.25f);
                fx.Announce("WALKED AWAY", Theme.Negative, name, 1.6f);
                break;
            default:
                fx.Burst(at.ToVector2(), Theme.TextMuted, 12, 160, 3);
                break;
        }
    }

    public void Draw(UiContext ui, GameSession session, Rectangle bounds)
    {
        UiToolkit.DrawPanel(ui, bounds, "SPONSORSHIP MARKET");
        DrawRosterNote(ui, session, bounds);

        var available = GetAvailableGolfers(session);
        DrawGolferTable(ui, session, GetTableBounds(bounds), available);

        var panel = GetTalksBounds(bounds);
        ui.FillRectangle(panel, Theme.PanelRaised);
        ui.DrawBorder(panel, Theme.PanelBorder, 2);

        if (_unlistedGolfer is not null)
            DrawUnlisted(ui, panel, _unlistedGolfer, _unlistedReason);
        else if (_negotiation is not null)
            DrawTalks(ui, panel, _negotiation);
        else if (_blockedGolfer is not null)
            DrawBlocked(ui, panel, _blockedGolfer, _blockedReason);
        else
            ui.DrawText("NO AVAILABLE FREE AGENTS", new Vector2(panel.X + 16, panel.Y + 16), Theme.TextMuted, 2);
    }

    /// <summary>
    /// Opens this golfer from another screen. A golfer on the market is selected and scrolled into view;
    /// one who isn't gets a note in the talks panel saying who has them.
    /// </summary>
    public void FocusGolfer(GameSession session, Guid golferId)
    {
        _feedback = string.Empty;
        var available = GetAvailableGolfers(session);
        if (available.Any(g => g.Id == golferId))
        {
            _unlistedGolfer = null;
            _selectedGolferId = golferId;
            _table.ScrollTo(golferId);
            EnsureTalks(session, available);
            return;
        }

        var state = session.State;
        _unlistedGolfer = state.Golfers.FirstOrDefault(g => g.Id == golferId);
        var ours = state.PlayerBrand.Contracts.FirstOrDefault(c => c.GolferId == golferId && c.IsActiveForWeek(state.CurrentWeekNumber));
        var rival = state.CompetitorBrands.FirstOrDefault(b => b.IsSponsoring(golferId));
        _unlistedReason = ours is not null
            ? $"SIGNED WITH YOU UNTIL {Formatters.WeekLabel(ours.EndWeek)}. TALKS OPEN HERE WHEN THE DEAL IS UP FOR RENEWAL OR A RIVAL BIDS."
            : rival is not null
                ? $"SIGNED WITH {rival.Name.ToUpperInvariant()}. THEY COME BACK TO THE MARKET WHEN THAT DEAL ENDS."
                : "NOT ON THE MARKET RIGHT NOW.";
    }

    /// <summary>Forgets everything on screen. Needed for a new season: its weeks count from 1 again and golfers have changed.</summary>
    public void Reset()
    {
        _negotiation = null;
        _blockedGolfer = null;
        _unlistedGolfer = null;
        _selectedGolferId = null;
        _feedback = string.Empty;
    }

    /// <summary>Back to the normal market view, e.g. when the tab is opened directly.</summary>
    public void ClearFocus() => _unlistedGolfer = null;

    private static void DrawUnlisted(UiContext ui, Rectangle panel, Golfer golfer, string reason)
    {
        ui.DrawText(golfer.FullName.ToUpperInvariant(), new Vector2(panel.X + 16, panel.Y + 14), Theme.TextPrimary, 2);
        var y = panel.Y + 52;
        foreach (var line in Wrap(ui, reason, panel.Width - 32))
        {
            ui.DrawText(line.Trim(), new Vector2(panel.X + 16, y), Theme.TextMuted, 1);
            y += LineHeight;
        }

        ui.DrawText("CLICK A GOLFER IN THE LIST TO TALK TERMS.", new Vector2(panel.X + 16, y + 12), Theme.AccentHighlight, 1);
    }

    /// <summary>Title-bar note: how big the roster is and how much that adds to new retainer asks.</summary>
    private static void DrawRosterNote(UiContext ui, GameSession session, Rectangle bounds)
    {
        var roster = session.OtherSponsoredGolfers(Guid.Empty);
        var premium = GolferMarketValueService.RosterPremium(roster);
        var free = GolferMarketValueService.FreeRosterSpots;

        var (text, color) = premium > 1m
            ? ($"ROSTER {roster} - NEW RETAINER ASKS +{(premium - 1m) * 100m:0}%", Theme.Negative)
            : ($"ROSTER {roster} OF {free} - ASKS RISE AFTER {free}", Theme.TextMuted);

        ui.DrawText(text, new Vector2(bounds.Right - 16 - ui.MeasureText(text, 1).X, bounds.Y + 14), color, 1);
    }

    // ---------- Talks state ----------

    private void EnsureTalks(GameSession session, IReadOnlyList<Golfer> available)
    {
        // Keep showing talks that just ended in a signing, even though the golfer has left the free-agent list.
        var keepSigned = _negotiation is { Status: NegotiationStatus.Signed } signed
                         && signed.Golfer.Id == _selectedGolferId
                         && signed.Week == session.State.CurrentWeekNumber;
        if (keepSigned)
            return;

        if (_selectedGolferId is null || available.All(g => g.Id != _selectedGolferId))
            _selectedGolferId = available.FirstOrDefault()?.Id;

        var golfer = available.FirstOrDefault(g => g.Id == _selectedGolferId);
        if (golfer is null)
        {
            _negotiation = null;
            _blockedGolfer = null;
            return;
        }

        var upToDate = _negotiation is not null
                       && _negotiation.Golfer.Id == golfer.Id
                       && _negotiation.Week == session.State.CurrentWeekNumber;
        if (upToDate)
            return;

        // Refusals have no side effects, so a blocked golfer is simply re-checked every frame.
        if (session.TryStartNegotiation(golfer, out var negotiation, out var reason))
        {
            _negotiation = negotiation;
            _blockedGolfer = null;
            _blockedReason = string.Empty;

            var lastOffer = negotiation!.History.LastOrDefault(h => h.PlayerOffer is not null)?.PlayerOffer;
            if (lastOffer is not null)
                SetFields(lastOffer);
            else
                SetFieldsToAsk(negotiation.Market);
        }
        else
        {
            _negotiation = null;
            _blockedGolfer = golfer;
            _blockedReason = reason;
        }
    }

    private void SetFields(ContractOffer offer)
    {
        _offerWeeklyRetainer = offer.WeeklyRetainer;
        _offerSigningBonus = offer.SigningBonus;
        _offerShareRate = offer.WinningsShareRate;
        _offerDurationWeeks = offer.DurationWeeks;
    }

    private void SetFieldsToAsk(GolferMarketValue market)
    {
        _offerWeeklyRetainer = market.MinWeeklyRetainer;
        _offerSigningBonus = market.MinSigningBonus;
        _offerShareRate = market.MaxWinningsShare;
        _offerDurationWeeks = DefaultDurationWeeks;
    }

    /// <summary>Button 0..3 = big down, small down, small up, big up.</summary>
    private void AdjustField(OfferField field, int button)
    {
        var direction = button < 2 ? -1 : 1;
        var big = button is 0 or 3;

        switch (field)
        {
            case OfferField.WeeklyRetainer:
                _offerWeeklyRetainer = Math.Max(0m, _offerWeeklyRetainer + direction * (big ? 1_000m : 100m));
                break;
            case OfferField.SigningBonus:
                _offerSigningBonus = Math.Max(0m, _offerSigningBonus + direction * (big ? 10_000m : 1_000m));
                break;
            case OfferField.ShareRate:
                _offerShareRate = Math.Clamp(_offerShareRate + direction * (big ? 0.03m : 0.01m), 0m, 0.35m);
                break;
            case OfferField.Duration:
                _offerDurationWeeks = Math.Clamp(_offerDurationWeeks + direction * (big ? 12 : 1), MinDurationWeeks, MaxDurationWeeks);
                break;
        }
    }

    private static string OutcomeText(Negotiation negotiation) => negotiation.Status switch
    {
        NegotiationStatus.Signed => $"SIGNED {negotiation.Golfer.FullName.ToUpperInvariant()}!",
        NegotiationStatus.WalkedAway => "TALKS COLLAPSED",
        _ => string.Empty
    };

    // ---------- Drawing ----------

    private void DrawGolferTable(UiContext ui, GameSession session, Rectangle tableBounds, IReadOnlyList<Golfer> available)
    {
        var rows = available
            .Select(g =>
            {
                var ask = session.GetAsk(g);
                return new TableRow(new[]
                {
                    g.FullName.ToUpperInvariant(),
                    g.Overall.ToString(),
                    g.Popularity.ToString(),
                    g.Marketability.ToString(),
                    Formatters.Money(ask.MinWeeklyRetainer),
                    Formatters.Money(ask.MinSigningBonus),
                    Formatters.Percent(ask.MaxWinningsShare),
                    StatusFor(session, g)
                }, g.Id, g.Id == _selectedGolferId && _unlistedGolfer is null);
            })
            .ToArray();

        _table.Draw(ui, tableBounds, ["GOLFER", "OVR", "POP", "MKT", "ASK/WK", "BONUS", "MAX CUT", "TALKS"], ColumnWidths, rows);
    }

    private static string StatusFor(GameSession session, Golfer golfer)
    {
        if (session.State.NegotiationLockouts.TryGetValue(golfer.Id, out var returnWeek) && session.State.CurrentWeekNumber < returnWeek)
            return $"BACK IN {Weeks(returnWeek - session.State.CurrentWeekNumber)}";

        if (session.GetRivalBid(golfer.Id) is not null)
            return "RIVAL BID!";

        if (session.IsInRenewalWindow(golfer.Id))
        {
            var end = session.State.PlayerBrand.Contracts.First(c => c.GolferId == golfer.Id && c.IsActiveForWeek(session.State.CurrentWeekNumber)).EndWeek;
            return $"RENEW: {Weeks(end - session.State.CurrentWeekNumber + 1)}";
        }

        var talks = session.GetNegotiation(golfer.Id);
        return talks switch
        {
            { Status: NegotiationStatus.Open, Round: > 0 } => "IN TALKS",
            { Status: NegotiationStatus.WalkedAway } => "WALKED OUT",
            _ => string.Empty
        };
    }

    private static string Weeks(int count) => count == 1 ? "1 WK" : $"{count} WKS";

    private static void DrawBlocked(UiContext ui, Rectangle panel, Golfer golfer, string reason)
    {
        ui.DrawText(golfer.FullName.ToUpperInvariant(), new Vector2(panel.X + 16, panel.Y + 14), Theme.TextPrimary, 2);
        ui.DrawText(reason, new Vector2(panel.X + 16, panel.Y + 52), Theme.Negative, 1);
    }

    private void DrawTalks(UiContext ui, Rectangle panel, Negotiation n)
    {
        var x = panel.X + 16;
        var innerWidth = panel.Width - 32;

        // Header: name, mood, patience
        ui.DrawText(n.Golfer.FullName.ToUpperInvariant(), new Vector2(x, panel.Y + 12), Theme.TextPrimary, 2);
        var moodText = $"MOOD: {MoodLabel(n.Mood)}";
        ui.DrawText(moodText, new Vector2(panel.Right - 16 - ui.MeasureText(moodText, 1).X, panel.Y + 18), MoodColor(n.Mood), 1);

        var barY = panel.Y + 48;
        var (kindLabel, kindColor) = n.Kind switch
        {
            NegotiationKind.Renewal => ("RENEWAL  ", Theme.AccentHighlight),
            NegotiationKind.RivalMatch => ("RIVAL BID  ", Theme.Negative),
            _ => (string.Empty, Theme.TextMuted)
        };
        var roundText = $"ROUND {n.Round}";

        // The bar shrinks so the deal type and round always fit, right-aligned inside the panel.
        var tagWidth = (int)(ui.MeasureText(kindLabel, 1).X + ui.MeasureText(roundText, 1).X);
        var tagX = panel.Right - 16 - tagWidth;
        ui.DrawText("PATIENCE", new Vector2(x, barY), Theme.TextMuted, 1);
        var bar = new Rectangle(x + 86, barY + 3, Math.Clamp(tagX - 16 - (x + 86), 40, 260), 12);
        ui.FillRectangle(bar, Theme.Panel);
        var pct = n.MaxPatience > 0 ? n.Patience / (float)n.MaxPatience : 0f;
        if (pct > 0f)
            ui.FillRectangle(new Rectangle(bar.X, bar.Y, (int)(bar.Width * pct), bar.Height), pct > 0.6f ? Theme.Positive : pct > 0.3f ? Theme.Accent : Theme.Negative);
        ui.DrawBorder(bar, Theme.PanelBorder, 1);
        ui.DrawText(kindLabel, new Vector2(tagX, barY), kindColor, 1);
        ui.DrawText(roundText, new Vector2(tagX + ui.MeasureText(kindLabel, 1).X, barY), Theme.TextMuted, 1);

        // Dialogue log, newest at the bottom
        var stackTop = GetCounterBoxBounds(panel).Y;
        var log = new Rectangle(x, panel.Y + 72, innerWidth, stackTop - 8 - (panel.Y + 72));
        ui.FillRectangle(log, Theme.Panel);
        ui.DrawBorder(log, Theme.PanelBorder, 1);
        DrawDialogue(ui, log, n);

        DrawCounterBox(ui, GetCounterBoxBounds(panel), n);

        var open = n.Status == NegotiationStatus.Open;
        DrawOfferRow(ui, panel, OfferField.WeeklyRetainer, "WEEKLY RETAINER", MoneyExact(_offerWeeklyRetainer), $"ASK {MoneyExact(n.Market.MinWeeklyRetainer)}", open);
        DrawOfferRow(ui, panel, OfferField.SigningBonus, "SIGNING BONUS", MoneyExact(_offerSigningBonus), $"ASK {MoneyExact(n.Market.MinSigningBonus)}", open);
        DrawOfferRow(ui, panel, OfferField.ShareRate, "BRAND CUT", Formatters.Percent(_offerShareRate), $"MAX {Formatters.Percent(n.Market.MaxWinningsShare)}", open);
        DrawOfferRow(ui, panel, OfferField.Duration, "LENGTH (WEEKS)", _offerDurationWeeks.ToString(), $"TO {Formatters.WeekLabel(n.Week + _offerDurationWeeks - 1)}", open);

        if (_feedback.Length > 0)
            ui.DrawText(_feedback, new Vector2(x, GetActionButtonBounds(panel, 0).Y - 20), Theme.AccentHighlight, 1);

        DrawButton(ui, GetActionButtonBounds(panel, 0), "SUBMIT OFFER", open);
        DrawButton(ui, GetActionButtonBounds(panel, 1), "ACCEPT COUNTER", n.Counter is not null);
        DrawButton(ui, GetActionButtonBounds(panel, 2), "COPY COUNTER", n.Counter is not null);
        DrawButton(ui, GetActionButtonBounds(panel, 3), n.Kind == NegotiationKind.RivalMatch ? "RELEASE" : "RESET TO ASK", open);
    }

    private static void DrawDialogue(UiContext ui, Rectangle log, Negotiation n)
    {
        var speaker = LastName(n.Golfer);
        var lines = new List<(string Text, Color Color)>();
        foreach (var exchange in n.History)
        {
            if (exchange.PlayerOffer is { } offer)
                lines.AddRange(Wrap(ui, $"YOU: {Terms(offer)}", log.Width - 16).Select(l => (l, Theme.TextMuted)));
            lines.AddRange(Wrap(ui, $"{speaker}: {exchange.GolferLine}", log.Width - 16).Select(l => (l, MoodColor(exchange.Mood))));
        }

        var capacity = Math.Max(1, (log.Height - 12) / LineHeight);
        var y = log.Y + 6;
        foreach (var (text, color) in lines.Skip(Math.Max(0, lines.Count - capacity)))
        {
            ui.DrawText(text, new Vector2(log.X + 8, y), color, 1);
            y += LineHeight;
        }
    }

    private static void DrawCounterBox(UiContext ui, Rectangle box, Negotiation n)
    {
        ui.FillRectangle(box, Theme.Panel);
        ui.DrawBorder(box, Theme.PanelBorder, 1);
        var first = new Vector2(box.X + 8, box.Y + 6);
        var second = new Vector2(box.X + 8, box.Y + 8 + ui.PixelFont.LineHeight(1));

        switch (n.Status)
        {
            case NegotiationStatus.Signed:
                ui.DrawText(ui.FitText($"DEAL SIGNED - GRADE: {GradeLabel(n.Grade)}", box.Width - 16), first, GradeColor(n.Grade), 1);
                ui.DrawText(ui.FitText(RevealText(n), box.Width - 16), second, Theme.TextMuted, 1);
                break;
            case NegotiationStatus.WalkedAway:
                ui.DrawText(ui.FitText(n.Kind == NegotiationKind.RivalMatch ? "TALKS COLLAPSED - THEY TOOK THE RIVAL'S OFFER" : $"TALKS COLLAPSED - BACK AT THE TABLE IN {Negotiation.LockoutWeeks} WEEKS", box.Width - 16), first, Theme.Negative, 1);
                ui.DrawText(ui.FitText(RevealText(n), box.Width - 16), second, Theme.TextMuted, 1);
                break;
            default:
                if (n.Counter is { } counter)
                {
                    ui.DrawText(ui.FitText("THEIR COUNTER:", box.Width - 16), first, Theme.TextMuted, 1);
                    ui.DrawText(ui.FitText(Terms(counter), box.Width - 16), second, Theme.AccentHighlight, 1);
                }
                else
                {
                    ui.DrawText(ui.FitText("NO COUNTER YET - MAKE YOUR OPENING OFFER.", box.Width - 16), first, Theme.TextMuted, 1);
                    ui.DrawText(ui.FitText("READ WHAT THEY SAY - EACH GOLFER WANTS DIFFERENT TERMS.", box.Width - 16), second, Theme.TextMuted, 1);
                }
                break;
        }
    }

    private void DrawOfferRow(UiContext ui, Rectangle panel, OfferField field, string label, string value, string reference, bool enabled)
    {
        var row = GetOfferRowBounds(panel, field);
        var textColor = enabled ? Theme.TextPrimary : Theme.TextMuted;
        ui.DrawText(label, new Vector2(row.X, row.Y + 6), Theme.TextMuted, 1);
        ui.DrawText(value, new Vector2(row.X + 150, row.Y + 6), textColor, 1);
        // Skip the ASK / MAX hint on narrow windows rather than draw it under the step buttons.
        var stepLeft = GetStepButtonBounds(panel, field, 0).X;
        if (row.X + 260 + ui.MeasureText(reference, 1).X <= stepLeft - 8)
            ui.DrawText(reference, new Vector2(row.X + 260, row.Y + 6), Theme.TextMuted, 1);

        string[] labels = ["--", "-", "+", "++"];
        for (var i = 0; i < 4; i++)
            DrawButton(ui, GetStepButtonBounds(panel, field, i), labels[i], enabled);
    }

    private static void DrawButton(UiContext ui, Rectangle bounds, string label, bool enabled)
    {
        ui.FillRectangle(bounds, enabled ? Theme.Accent : Theme.Panel);
        ui.DrawBorder(bounds, enabled ? Theme.AccentHighlight : Theme.PanelBorder, 1);
        // On narrow windows "SUBMIT OFFER" becomes "SUBMIT", and so on.
        if (ui.MeasureText(label, 1).X > bounds.Width - 8)
            label = label.Split(' ')[0];
        ui.DrawCenteredText(label, bounds, enabled ? Theme.Header : Theme.TextMuted, 1);
    }

    // ---------- Text helpers ----------

    private static string Terms(ContractOffer offer) =>
        $"{MoneyExact(offer.WeeklyRetainer)}/WK  {MoneyExact(offer.SigningBonus)} BONUS  {Formatters.Percent(offer.WinningsShareRate)} CUT  {offer.DurationWeeks} WKS";

    private static string RevealText(Negotiation n) =>
        $"THEY WERE {NegotiationLines.PersonalityName(n.Profile.Personality)}: CARED MOST ABOUT {NegotiationLines.TermName(n.Profile.TopPriority)}, WANTED {n.Profile.PreferredDurationWeeks} WKS";

    private static string MoneyExact(decimal amount) =>
        decimal.Round(amount, 0).ToString("#,0", System.Globalization.CultureInfo.InvariantCulture);

    private static string LastName(Golfer golfer) =>
        golfer.FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).Last().ToUpperInvariant();

    private static IEnumerable<string> Wrap(UiContext ui, string text, int maxWidth)
    {
        var line = string.Empty;
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = line.Length == 0 ? word : $"{line} {word}";
            if (line.Length > 0 && ui.MeasureText(candidate, 1).X > maxWidth)
            {
                yield return line;
                line = "  " + word;
            }
            else
            {
                line = candidate;
            }
        }

        if (line.Length > 0)
            yield return line;
    }

    private static string MoodLabel(NegotiationMood mood) => mood switch
    {
        NegotiationMood.Insulted => "INSULTED",
        NegotiationMood.Unimpressed => "UNIMPRESSED",
        NegotiationMood.Interested => "INTERESTED",
        NegotiationMood.Close => "CLOSE",
        NegotiationMood.Delighted => "DELIGHTED",
        NegotiationMood.Gone => "GONE",
        _ => "LISTENING"
    };

    private static Color MoodColor(NegotiationMood mood) => mood switch
    {
        NegotiationMood.Insulted or NegotiationMood.Gone => Theme.Negative,
        NegotiationMood.Unimpressed => Theme.Accent,
        NegotiationMood.Close or NegotiationMood.Delighted => Theme.Positive,
        _ => Theme.TextPrimary
    };

    private static string GradeLabel(DealGrade? grade) => grade switch
    {
        DealGrade.Steal => "STEAL",
        DealGrade.Good => "GOOD DEAL",
        DealGrade.Fair => "FAIR",
        _ => "OVERPAID"
    };

    private static Color GradeColor(DealGrade? grade) => grade switch
    {
        DealGrade.Steal or DealGrade.Good => Theme.Positive,
        DealGrade.Fair => Theme.AccentHighlight,
        _ => Theme.Negative
    };

    // ---------- Layout ----------

    private static Rectangle GetTableBounds(Rectangle bounds) =>
        new(bounds.X + 16, bounds.Y + 52, TableWidth, bounds.Height - 52 - 34);


    private static Rectangle GetTalksBounds(Rectangle bounds)
    {
        var x = bounds.X + 16 + TableWidth + 16;
        return new Rectangle(x, bounds.Y + 52, bounds.Right - 16 - x, bounds.Height - 68);
    }

    private static Rectangle GetActionButtonBounds(Rectangle panel, int index)
    {
        const int gap = 8;
        var width = (panel.Width - 32 - gap * 3) / 4;
        return new Rectangle(panel.X + 16 + index * (width + gap), panel.Bottom - 46, width, 34);
    }

    private static Rectangle GetOfferRowBounds(Rectangle panel, OfferField field)
    {
        var top = panel.Bottom - 46 - 24 - 4 * OfferRowHeight;
        return new Rectangle(panel.X + 16, top + (int)field * OfferRowHeight, panel.Width - 32, OfferRowHeight - 2);
    }

    private static Rectangle GetStepButtonBounds(Rectangle panel, OfferField field, int index)
    {
        var row = GetOfferRowBounds(panel, field);
        return new Rectangle(row.Right - (4 - index) * 34, row.Y + 1, 30, row.Height - 2);
    }

    private static Rectangle GetCounterBoxBounds(Rectangle panel)
    {
        var offerTop = GetOfferRowBounds(panel, OfferField.WeeklyRetainer).Y;
        return new Rectangle(panel.X + 16, offerTop - 10 - 52, panel.Width - 32, 52);
    }

    private static List<Golfer> GetAvailableGolfers(GameSession session)
    {
        var state = session.State;
        var week = state.CurrentWeekNumber;
        var takenByPlayer = state.PlayerBrand.Contracts
            .Where(c => c.IsActiveForWeek(week))
            .Select(c => c.GolferId)
            .ToHashSet();

        var takenByCompetitors = state.CompetitorBrands
            .SelectMany(b => b.SponsoredGolferIds)
            .ToHashSet();

        // Your own golfers appear at the top when a rival has bid for them or their deal is up for renewal.
        var needAnswer = state.Golfers
            .Where(g => session.GetRivalBid(g.Id) is not null || session.IsInRenewalWindow(g.Id))
            .OrderByDescending(g => session.GetRivalBid(g.Id) is not null)
            .ThenByDescending(g => g.Overall);

        var freeAgents = state.Golfers
            .Where(g => !takenByPlayer.Contains(g.Id) && !takenByCompetitors.Contains(g.Id))
            .OrderByDescending(g => g.Overall)
            .ThenByDescending(g => g.Marketability);

        return needAnswer.Concat(freeAgents).ToList();
    }

    private enum OfferField
    {
        WeeklyRetainer,
        SigningBonus,
        ShareRate,
        Duration
    }
}
