using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Enums;

namespace GolfBrandSim.Core.Simulation;

/// <summary>One line of the negotiation log: the player's offer (if any) and the golfer's reply.</summary>
public sealed record NegotiationExchange(ContractOffer? PlayerOffer, string GolferLine, NegotiationMood Mood);

/// <summary>
/// A round-based haggle with one golfer. The golfer scores each offer with hidden personal weights
/// (<see cref="NegotiationProfile"/>), accepts once it meets their current demand, and otherwise answers
/// with a counteroffer and a hint. Their demand drops each round; every round costs patience, and at
/// zero patience they walk away.
/// </summary>
public sealed class Negotiation
{
    /// <summary>Weeks a golfer refuses to talk after walking away.</summary>
    public const int LockoutWeeks = 4;

    /// <summary>Most a single term can contribute (as a multiple of the market ask).</summary>
    public const double TermScoreCap = 1.6;

    private const double ConcessionRate = 0.65;
    private const int RoundPatienceCost = 15;
    private const int InsultPatienceCost = 25;
    private const int StallPatienceCost = 10;
    private const double InsultThreshold = 0.75;
    private const int LowPatienceWarning = 30;

    private readonly List<NegotiationExchange> _history = new();
    private double? _lastSatisfaction;
    private int _rejections;

    public Negotiation(
        Golfer golfer,
        GolferMarketValue market,
        NegotiationProfile profile,
        int week,
        NegotiationKind kind = NegotiationKind.NewSigning,
        string? openingLine = null)
    {
        Golfer = golfer;
        Market = market;
        Profile = profile;
        Week = week;
        Kind = kind;
        MaxPatience = profile.StartingPatience;
        Patience = profile.StartingPatience;
        _history.Add(new NegotiationExchange(null, openingLine ?? NegotiationLines.Opening(profile), NegotiationMood.Neutral));
    }

    /// <summary>New signing, renewal, or matching a rival's bid.</summary>
    public NegotiationKind Kind { get; }

    public Golfer Golfer { get; }

    public GolferMarketValue Market { get; }

    /// <summary>Hidden from the player until talks end.</summary>
    public NegotiationProfile Profile { get; }

    /// <summary>The week these talks belong to.</summary>
    public int Week { get; }

    /// <summary>Offers submitted so far.</summary>
    public int Round { get; private set; }

    public int Patience { get; private set; }

    public int MaxPatience { get; }

    public NegotiationStatus Status { get; private set; } = NegotiationStatus.Open;

    public NegotiationMood Mood { get; private set; } = NegotiationMood.Neutral;

    /// <summary>The golfer's latest counteroffer; accepting it always signs.</summary>
    public ContractOffer? Counter { get; private set; }

    public ContractOffer? FinalTerms { get; private set; }

    public DealGrade? Grade { get; private set; }

    public IReadOnlyList<NegotiationExchange> History => _history;

    /// <summary>The satisfaction the golfer wants right now. Starts high and concedes toward their floor.</summary>
    public double CurrentDemand =>
        Profile.FloorDemand + (Profile.OpeningDemand - Profile.FloorDemand) * Math.Pow(ConcessionRate, _rejections);

    /// <summary>How happy this golfer is with an offer: 1.0 = exactly the market ask on every term they care about.</summary>
    public double Satisfaction(ContractOffer offer) =>
        Enum.GetValues<NegotiationTerm>().Sum(term => Profile.WeightOf(term) * TermScore(term, offer));

    public double TermScore(NegotiationTerm term, ContractOffer offer) => term switch
    {
        NegotiationTerm.WeeklyRetainer => MoneyScore(offer.WeeklyRetainer, Market.MinWeeklyRetainer),
        NegotiationTerm.SigningBonus => MoneyScore(offer.SigningBonus, Market.MinSigningBonus),
        NegotiationTerm.WinningsShare => ShareScore(offer.WinningsShareRate),
        _ => DurationScore(offer.DurationWeeks)
    };

    public void Submit(ContractOffer offer, Random random)
    {
        EnsureOpen();
        if (offer.GolferId != Golfer.Id)
            throw new ArgumentException("Offer is for a different golfer.", nameof(offer));

        Round++;
        var satisfaction = Satisfaction(offer);
        var demand = CurrentDemand;

        // A little noise so the exact threshold can't be memorized, but skill still dominates.
        var jitter = (random.NextDouble() - 0.5) * 0.03;
        if (satisfaction >= demand + jitter)
        {
            Sign(offer, offer, satisfaction >= demand + 0.08 ? NegotiationLines.AcceptedEagerly : NegotiationLines.Accepted);
            return;
        }

        var insulted = satisfaction < InsultThreshold;
        var stalling = _lastSatisfaction is { } last && satisfaction <= last + 0.005;

        var cost = RoundPatienceCost + random.Next(-2, 3);
        if (insulted) cost += InsultPatienceCost;
        if (stalling) cost += StallPatienceCost;

        Patience = Math.Max(0, Patience - cost);
        _lastSatisfaction = satisfaction;
        _rejections++;

        if (Patience == 0)
        {
            Status = NegotiationStatus.WalkedAway;
            Mood = NegotiationMood.Gone;
            Counter = null;
            _history.Add(new NegotiationExchange(offer, NegotiationLines.WalkedAway, Mood));
            return;
        }

        var gap = demand - satisfaction;
        Mood = insulted ? NegotiationMood.Insulted
            : gap < 0.04 ? NegotiationMood.Close
            : gap < 0.12 ? NegotiationMood.Interested
            : NegotiationMood.Unimpressed;

        Counter = BuildCounter(offer, CurrentDemand);
        _history.Add(new NegotiationExchange(offer, BuildReply(offer, insulted, stalling), Mood));
    }

    public void AcceptCounter()
    {
        EnsureOpen();
        if (Counter is null)
            throw new InvalidOperationException("There is no counteroffer to accept.");

        Sign(Counter, Counter, NegotiationLines.Accepted);
    }

    /// <summary>Grades a deal from the brand's side, using the market's neutral weighting.</summary>
    public static DealGrade GradeDeal(ContractOffer terms, GolferMarketValue market)
    {
        var cost = ContractNegotiationService.CalculateWeightedScore(terms, market);
        return cost switch
        {
            < 0.95 => DealGrade.Steal,
            < 1.00 => DealGrade.Good,
            <= 1.08 => DealGrade.Fair,
            _ => DealGrade.Overpaid
        };
    }

    private void Sign(ContractOffer terms, ContractOffer logged, string line)
    {
        Status = NegotiationStatus.Signed;
        Mood = NegotiationMood.Delighted;
        FinalTerms = terms;
        Grade = GradeDeal(terms, Market);
        Counter = null;
        _history.Add(new NegotiationExchange(logged, line, Mood));
    }

    private string BuildReply(ContractOffer offer, bool insulted, bool stalling)
    {
        var parts = new List<string>();

        if (insulted)
            parts.Add(NegotiationLines.Insulted);
        else if (stalling)
            parts.Add(NegotiationLines.Stalling);

        var terms = Enum.GetValues<NegotiationTerm>();

        // Praise a term they care about that is well above the ask: a tell about their priorities.
        if (!insulted)
        {
            var liked = terms
                .Where(t => Profile.WeightOf(t) >= 0.25 && t != NegotiationTerm.Duration && TermScore(t, offer) >= 1.15)
                .OrderByDescending(Profile.WeightOf)
                .ToList();
            if (liked.Count > 0)
                parts.Add(NegotiationLines.Praise(liked[0]));
        }

        // Complain about the term with the biggest weighted shortfall; if nothing is short, about what they value most.
        var shortTerms = terms
            .Select(t => (Term: t, Shortfall: 1.0 - TermScore(t, offer)))
            .Where(x => x.Shortfall > 0.001)
            .OrderByDescending(x => Profile.WeightOf(x.Term) * x.Shortfall)
            .ToList();

        if (shortTerms.Count > 0)
            parts.Add(NegotiationLines.Complaint(shortTerms[0].Term, shortTerms[0].Shortfall, offer.DurationWeeks > Profile.PreferredDurationWeeks));
        else
            parts.Add(NegotiationLines.Complaint(Profile.TopPriority, 0.0, false));

        if (Patience < LowPatienceWarning)
            parts.Add(NegotiationLines.LowPatience);

        return string.Join(" ", parts);
    }

    /// <summary>
    /// Starts from the player's offer and improves the terms the golfer cares about most until it meets
    /// <paramref name="target"/>. Never makes any term worse for the golfer than the player offered.
    /// </summary>
    private ContractOffer BuildCounter(ContractOffer from, double target)
    {
        var bonus = from.SigningBonus;
        var retainer = from.WeeklyRetainer;
        var share = from.WinningsShareRate;
        var duration = from.DurationWeeks;

        ContractOffer Current() => new(Guid.NewGuid(), Golfer.Id, bonus, retainer, share, duration, Week);

        foreach (var term in Enum.GetValues<NegotiationTerm>().OrderByDescending(Profile.WeightOf))
        {
            var current = Current();
            var gap = target - Satisfaction(current);
            if (gap <= 0)
                break;

            var weight = Profile.WeightOf(term);
            var needed = Math.Min(TermScoreCap, TermScore(term, current) + gap / weight);

            switch (term)
            {
                case NegotiationTerm.WeeklyRetainer when Market.MinWeeklyRetainer > 0:
                    retainer = Math.Max(retainer, RoundUp(Market.MinWeeklyRetainer * (decimal)needed, 100m));
                    break;
                case NegotiationTerm.SigningBonus when Market.MinSigningBonus > 0:
                    bonus = Math.Max(bonus, RoundUp(Market.MinSigningBonus * (decimal)needed, 1_000m));
                    break;
                case NegotiationTerm.WinningsShare when Market.MaxWinningsShare > 0:
                    var wanted = Market.MaxWinningsShare * (2m - (decimal)needed);
                    share = Math.Min(share, Math.Max(0m, Math.Floor(wanted * 100m) / 100m));
                    break;
                case NegotiationTerm.Duration:
                    duration = Profile.PreferredDurationWeeks;
                    break;
            }
        }

        return Current();
    }

    private void EnsureOpen()
    {
        if (Status != NegotiationStatus.Open)
            throw new InvalidOperationException("These talks are over.");
    }

    private static double MoneyScore(decimal offered, decimal ask) =>
        ask > 0m ? Math.Min(TermScoreCap, (double)(offered / ask)) : 1.0;

    /// <summary>A lower brand cut is better for the golfer: 1.0 at their maximum, rising as the cut drops.</summary>
    private double ShareScore(decimal offeredShare) =>
        Market.MaxWinningsShare > 0m
            ? Math.Clamp(1.0 + (double)((Market.MaxWinningsShare - offeredShare) / Market.MaxWinningsShare), 0.0, TermScoreCap)
            : 1.0;

    /// <summary>
    /// 1.0 at the preferred length, falling off either side. Tying up a golfer for more than a season when they don't want
    /// it can lose the whole term, so long deals have to be paid for elsewhere.
    /// </summary>
    private double DurationScore(int weeks)
    {
        var preferred = Profile.PreferredDurationWeeks;
        var distance = Math.Abs(weeks - preferred) / (double)preferred;
        return Math.Clamp(1.0 - 0.6 * distance, weeks > SeasonCalendar.WeeksPerSeason ? 0.0 : 0.4, 1.0);
    }

    private static decimal RoundUp(decimal value, decimal increment) =>
        Math.Ceiling(value / increment) * increment;
}
