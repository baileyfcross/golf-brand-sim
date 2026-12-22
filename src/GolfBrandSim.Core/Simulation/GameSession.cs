using GolfBrandSim.Core.Design;
using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Enums;
using GolfBrandSim.Core.Finance;

namespace GolfBrandSim.Core.Simulation;

public sealed class GameSession
{
    private readonly WeeklyGameLoop _weeklyGameLoop;
    private readonly ContractNegotiationService _negotiationService;
    private readonly Random _offSeasonRandom;

    // Talks last for the current week only; a new week means fresh talks (and refilled patience).
    private readonly Dictionary<Guid, Negotiation> _negotiationsThisWeek = new();

    public GameSession(
        GameState state,
        WeeklyGameLoop weeklyGameLoop,
        ContractNegotiationService? negotiationService = null,
        Random? offSeasonRandom = null)
    {
        State = state;
        _weeklyGameLoop = weeklyGameLoop;
        _negotiationService = negotiationService ?? new ContractNegotiationService(new Random());
        _offSeasonRandom = offSeasonRandom ?? new Random();
    }

    public GameState State { get; }

    public bool CanAdvanceWeek => !State.IsSeasonComplete && !State.IsBankrupt;

    public WeekSimulationResult AdvanceWeek()
    {
        var result = _weeklyGameLoop.Advance(State);
        _negotiationsThisWeek.Clear();
        return result;
    }

    /// <summary>Starts the season after a finished one: golfers age, some retire, and running deals carry on.</summary>
    public OffSeasonNews StartNextSeason()
    {
        var news = SeasonRollover.Start(State, new SeasonGenerator(), _offSeasonRandom);
        _negotiationsThisWeek.Clear();
        return news;
    }

    /// <summary>Trades fan points for a skin pack.</summary>
    public bool TryBuyPack() => State.PlayerBrand.BuyPack();

    /// <summary>Opens a pack; duplicates come back as fan points.</summary>
    public IReadOnlyList<PackCard> OpenPack(Random random) => SkinCatalog.OpenPack(State.PlayerBrand, random);

    /// <summary>This week's talks with a golfer, if any have been opened.</summary>
    public Negotiation? GetNegotiation(Guid golferId) =>
        _negotiationsThisWeek.TryGetValue(golferId, out var negotiation) ? negotiation : null;

    /// <summary>
    /// Opens talks with a golfer, or resumes this week's talks with them (including talks that already ended,
    /// so patience can't be reset by reopening). Fails if the golfer is unavailable or refusing to talk.
    /// </summary>
    public bool TryStartNegotiation(Golfer golfer, out Negotiation? negotiation, out string blockedReason)
    {
        negotiation = null;
        blockedReason = string.Empty;
        var week = State.CurrentWeekNumber;

        if (_negotiationsThisWeek.TryGetValue(golfer.Id, out var existing))
        {
            negotiation = existing;
            return true;
        }

        if (State.IsBankrupt)
        {
            blockedReason = "THE BRAND IS BANKRUPT";
            return false;
        }

        if (State.IsSeasonComplete)
        {
            blockedReason = "THE SEASON IS OVER - TALKS REOPEN NEXT SEASON";
            return false;
        }

        var contract = State.PlayerBrand.Contracts.FirstOrDefault(c => c.GolferId == golfer.Id && c.IsActiveForWeek(week));
        if (contract is not null)
            return TryStartTalksWithOwnGolfer(golfer, contract, out negotiation, out blockedReason);

        var rival = State.CompetitorBrands.FirstOrDefault(b => b.IsSponsoring(golfer.Id));
        if (rival is not null)
        {
            blockedReason = $"SIGNED WITH {rival.Name}";
            return false;
        }

        if (State.NegotiationLockouts.TryGetValue(golfer.Id, out var returnWeek) && week < returnWeek)
        {
            blockedReason = $"NOT TAKING YOUR CALLS UNTIL {SeasonCalendar.Describe(returnWeek)}";
            return false;
        }

        negotiation = _negotiationService.Start(golfer, State.SeasonStandings, week, OtherSponsoredGolfers(golfer.Id));
        _negotiationsThisWeek[golfer.Id] = negotiation;
        return true;
    }

    /// <summary>The rival bid waiting for an answer for this golfer, if any.</summary>
    public RivalBid? GetRivalBid(Guid golferId) => State.RivalBids.FirstOrDefault(b => b.GolferId == golferId);

    /// <summary>True if this golfer is yours and their contract is close enough to its end to renew.</summary>
    public bool IsInRenewalWindow(Guid golferId)
    {
        var week = State.CurrentWeekNumber;
        var contract = State.PlayerBrand.Contracts.FirstOrDefault(c => c.GolferId == golferId && c.IsActiveForWeek(week));
        return contract is not null && contract.EndWeek - week + 1 <= RivalBidService.RenewalWindowWeeks;
    }

    /// <summary>Turns down the chance to match a rival's bid: the golfer leaves for the rival now.</summary>
    public bool TryLetGolferGo(Guid golferId, out string problem)
    {
        var bid = GetRivalBid(golferId);
        if (bid is null)
        {
            problem = "NO RIVAL BID FOR THIS GOLFER";
            return false;
        }

        problem = string.Empty;
        if (_negotiationsThisWeek.TryGetValue(golferId, out var talks) && talks.Status == NegotiationStatus.Open)
            _negotiationsThisWeek.Remove(golferId);

        RivalBidService.LoseGolferToRival(State, bid);
        return true;
    }

    /// <summary>A golfer dropped mid-deal refuses to talk for this long, so a deal can't be ended just to haggle a new one.</summary>
    public const int DroppedLockoutWeeks = 12;

    /// <summary>
    /// The one-off fee for ending a deal today: a quarter of the pay still to come, in whole weeks, and never more than
    /// 12 weeks' pay.
    /// </summary>
    public decimal FeeToEndDeal(SponsorshipContract contract)
    {
        var weeksLeft = Math.Max(0, contract.EndWeek - State.CurrentWeekNumber + 1);
        var weeksCharged = Math.Min(12, (weeksLeft + 3) / 4);
        return decimal.Round(contract.WeeklyRetainer * weeksCharged, 0, MidpointRounding.AwayFromZero);
    }

    /// <summary>What a golfer's results have paid the brand this season, and what the brand has paid them in retainers.</summary>
    public (decimal PrizeShare, decimal Pay) SeasonTotals(Golfer golfer)
    {
        // The books name the golfer, and names on tour are unique.
        decimal Sum(FinanceEntryType type) => State.FinanceLedger.Entries
            .Where(e => e.Type == type && e.Description.StartsWith(golfer.FullName + " ", StringComparison.Ordinal))
            .Sum(e => e.Amount);
        return (Sum(FinanceEntryType.SponsorshipIncome), -Sum(FinanceEntryType.OperatingExpense));
    }

    /// <summary>
    /// Ends one of the brand's deals early and charges the fee. The fee may take cash below zero: cutting costs has to be
    /// possible for a brand that is already in debt.
    /// </summary>
    public bool TryEndDeal(Guid golferId, out string problem)
    {
        var week = State.CurrentWeekNumber;
        var contract = State.PlayerBrand.Contracts.FirstOrDefault(c => c.GolferId == golferId && c.IsActiveForWeek(week));
        problem = State.IsBankrupt ? "THE BRAND IS BANKRUPT"
            : contract is null ? "THIS GOLFER HAS NO DEAL WITH YOU"
            : GetRivalBid(golferId) is not null ? "A RIVAL WANTS THEM - LET THEM GO FOR FREE IN THE MARKET"
            : string.Empty;
        if (problem.Length > 0)
            return false;

        var fee = FeeToEndDeal(contract!);
        var name = State.Golfers.FirstOrDefault(g => g.Id == golferId)?.FullName ?? contract!.ContractName;
        State.PlayerBrand.ReleaseGolfer(golferId, week);
        State.PlayerBrand.ApplyCashChange(-fee);
        State.FinanceLedger.Add(new FinanceEntry(Math.Min(week, SeasonCalendar.WeeksPerSeason), FinanceEntryType.DealEnded,
            $"{name} DEAL ENDED EARLY", -fee));
        State.NegotiationLockouts[golferId] = week + DroppedLockoutWeeks;
        _negotiationsThisWeek.Remove(golferId);
        return true;
    }

    /// <summary>How many golfers the player sponsors this week, not counting <paramref name="golferId"/>.</summary>
    public int OtherSponsoredGolfers(Guid golferId)
    {
        var week = State.CurrentWeekNumber;
        return State.PlayerBrand.Contracts
            .Where(c => c.IsActiveForWeek(week) && c.GolferId != golferId)
            .Select(c => c.GolferId)
            .Distinct()
            .Count();
    }

    /// <summary>What <paramref name="golfer"/> would ask this brand for today, roster premium included.</summary>
    public GolferMarketValue GetAsk(Golfer golfer) =>
        GolferMarketValueService.ForRoster(
            GolferMarketValueService.Calculate(golfer, State.SeasonStandings),
            OtherSponsoredGolfers(golfer.Id));

    private bool TryStartTalksWithOwnGolfer(Golfer golfer, SponsorshipContract contract, out Negotiation? negotiation, out string blockedReason)
    {
        negotiation = null;
        blockedReason = string.Empty;
        var week = State.CurrentWeekNumber;

        var bid = GetRivalBid(golfer.Id);
        if (bid is not null)
        {
            var rivalName = State.CompetitorBrands.FirstOrDefault(b => b.Id == bid.RivalBrandId)?.Name ?? "A RIVAL";
            negotiation = _negotiationService.StartRivalMatch(golfer, State.SeasonStandings, week, bid, rivalName, OtherSponsoredGolfers(golfer.Id));
        }
        else if (IsInRenewalWindow(golfer.Id))
        {
            if (State.NegotiationLockouts.TryGetValue(golfer.Id, out var returnWeek) && week < returnWeek)
            {
                blockedReason = $"NOT TALKING RENEWAL UNTIL {SeasonCalendar.Describe(returnWeek)}";
                return false;
            }

            negotiation = _negotiationService.StartRenewal(golfer, State.SeasonStandings, week, OtherSponsoredGolfers(golfer.Id));
        }
        else
        {
            var opensWeek = contract.EndWeek - RivalBidService.RenewalWindowWeeks + 1;
            blockedReason = $"SIGNED WITH YOU UNTIL {SeasonCalendar.Describe(contract.EndWeek)}. RENEWAL TALKS OPEN {SeasonCalendar.Describe(opensWeek)}";
            return false;
        }

        _negotiationsThisWeek[golfer.Id] = negotiation;
        return true;
    }

    /// <summary>
    /// Puts an offer to the golfer. Signs them if they accept; locks them out if they walk away.
    /// Returns false (and changes nothing) if the offer can't be made, with the reason in <paramref name="problem"/>.
    /// </summary>
    public bool TrySubmitOffer(Negotiation negotiation, ContractOffer offer, out string problem)
    {
        if (!CanAct(negotiation, offer.SigningBonus, out problem))
            return false;

        _negotiationService.Submit(negotiation, offer);
        FinishTurn(negotiation, offer);
        return true;
    }

    /// <summary>Accepts the golfer's latest counteroffer and signs them.</summary>
    public bool TryAcceptCounter(Negotiation negotiation, out string problem)
    {
        if (negotiation.Counter is null)
        {
            problem = "THERE IS NO COUNTEROFFER ON THE TABLE";
            return false;
        }

        if (!CanAct(negotiation, negotiation.Counter.SigningBonus, out problem))
            return false;

        var counter = negotiation.Counter;
        negotiation.AcceptCounter();
        FinishTurn(negotiation, counter);
        return true;
    }

    private bool CanAct(Negotiation negotiation, decimal signingBonus, out string problem)
    {
        problem = string.Empty;

        if (negotiation.Status != NegotiationStatus.Open)
            problem = "THESE TALKS ARE OVER";
        else if (negotiation.Week != State.CurrentWeekNumber || GetNegotiation(negotiation.Golfer.Id) != negotiation)
            problem = "THESE TALKS HAVE EXPIRED";
        else if (State.PlayerBrand.CashBalance < signingBonus)
            problem = "YOU CAN'T AFFORD THAT SIGNING BONUS";

        return problem.Length == 0;
    }

    private void FinishTurn(Negotiation negotiation, ContractOffer offer)
    {
        switch (negotiation.Status)
        {
            case NegotiationStatus.Signed:
                offer.Accept();
                if (negotiation.Kind == NegotiationKind.NewSigning)
                    State.PlayerBrand.SignGolferFromOffer(negotiation.FinalTerms!, State.CurrentWeekNumber);
                else
                    State.PlayerBrand.ResignGolferFromOffer(negotiation.FinalTerms!, State.CurrentWeekNumber);

                State.NegotiationLockouts.Remove(negotiation.Golfer.Id);
                if (GetRivalBid(negotiation.Golfer.Id) is { } matched)
                    State.RivalBids.Remove(matched);
                break;
            case NegotiationStatus.WalkedAway:
                offer.Reject();
                // Walking out on a rival match means taking the rival's offer; on a renewal, the deal just runs out.
                if (negotiation.Kind == NegotiationKind.RivalMatch && GetRivalBid(negotiation.Golfer.Id) is { } bid)
                    RivalBidService.LoseGolferToRival(State, bid);
                else
                    State.NegotiationLockouts[negotiation.Golfer.Id] = State.CurrentWeekNumber + Negotiation.LockoutWeeks;
                break;
            default:
                offer.Reject();
                break;
        }

        // Keep a rolling log of recent offers (last 20)
        State.RecentOffers.Add(offer);
        if (State.RecentOffers.Count > 20)
            State.RecentOffers.RemoveAt(0);
    }
}