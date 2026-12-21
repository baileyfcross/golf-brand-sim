using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Enums;

namespace GolfBrandSim.Core.Simulation;

/// <summary>Runs sponsorship negotiations (see <see cref="Negotiation"/>) and scores offers against market value.</summary>
public sealed class ContractNegotiationService
{
    private readonly Random _random;

    public ContractNegotiationService(Random random)
    {
        _random = random;
    }

    /// <summary>
    /// Opens talks with a free agent at their current market value. <paramref name="otherGolfers"/> is how many
    /// golfers the brand already sponsors; past a few, the retainer ask rises (see <see cref="GolferMarketValueService.RosterPremium"/>).
    /// </summary>
    public Negotiation Start(Golfer golfer, SeasonStandings standings, int week, int otherGolfers = 0)
    {
        var market = Ask(golfer, standings, otherGolfers);
        return new Negotiation(golfer, market, NegotiationProfile.For(golfer), week);
    }

    /// <summary>Opens renewal talks with one of your golfers whose contract is about to end.</summary>
    public Negotiation StartRenewal(Golfer golfer, SeasonStandings standings, int week, int otherGolfers = 0)
    {
        var market = Ask(golfer, standings, otherGolfers);
        var profile = NegotiationProfile.For(golfer);
        return new Negotiation(golfer, market, profile, week, NegotiationKind.Renewal, NegotiationLines.RenewalOpening(profile));
    }

    /// <summary>
    /// Opens talks to keep one of your golfers after a rival bid: the golfer's ask rises to the rival's
    /// money, and they will give the brand a smaller cut of their winnings.
    /// </summary>
    public Negotiation StartRivalMatch(Golfer golfer, SeasonStandings standings, int week, RivalBid bid, string rivalName, int otherGolfers = 0)
    {
        var market = Ask(golfer, standings, otherGolfers);
        var raised = new GolferMarketValue(
            RoundUp(market.MinWeeklyRetainer * bid.BidFactor, 100m),
            RoundUp(market.MinSigningBonus * bid.BidFactor, 1_000m),
            Math.Round(market.MaxWinningsShare / bid.BidFactor, 2));

        return new Negotiation(golfer, raised, NegotiationProfile.For(golfer), week,
            NegotiationKind.RivalMatch, NegotiationLines.RivalMatchOpening(rivalName));
    }

    private static GolferMarketValue Ask(Golfer golfer, SeasonStandings standings, int otherGolfers) =>
        GolferMarketValueService.ForRoster(GolferMarketValueService.Calculate(golfer, standings), otherGolfers);

    private static decimal RoundUp(decimal value, decimal increment) =>
        Math.Ceiling(value / increment) * increment;

    /// <summary>Puts an offer to the golfer. Check <see cref="Negotiation.Status"/> for the outcome.</summary>
    public void Submit(Negotiation negotiation, ContractOffer offer)
    {
        negotiation.Submit(offer, _random);
    }

    /// <summary>
    /// How generous an offer is at the market's neutral weighting: 1.0 = exactly the market ask, higher is
    /// more generous. Individual golfers weigh terms differently (see <see cref="NegotiationProfile"/>).
    /// </summary>
    public static double CalculateWeightedScore(ContractOffer offer, GolferMarketValue market)
    {
        // Score each component vs expectation (1.0 = meets expectation, >1.0 = exceeds)
        var retainerScore = market.MinWeeklyRetainer > 0
            ? (double)(offer.WeeklyRetainer / market.MinWeeklyRetainer)
            : 1.0;
        var bonusScore = market.MinSigningBonus > 0
            ? (double)(offer.SigningBonus / market.MinSigningBonus)
            : 1.0;
        var shareScore = ScoreWinningsShare(offer.WinningsShareRate, market.MaxWinningsShare);

        return retainerScore * 0.55 + bonusScore * 0.25 + shareScore * 0.20;
    }

    /// <summary>
    /// WinningsShareRate is the brand's cut of the golfer's winnings, so a lower cut is better for the golfer.
    /// Mirrors the other components: 1.0 at the golfer's maximum, up to 2.0 for no cut, down to 0 at double the maximum.
    /// </summary>
    private static double ScoreWinningsShare(decimal offeredShare, decimal maxShare)
    {
        if (maxShare <= 0m)
            return 1.0;

        var score = 1.0 + (double)((maxShare - offeredShare) / maxShare);
        return Math.Clamp(score, 0.0, 2.0);
    }
}
