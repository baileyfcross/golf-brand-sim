using GolfBrandSim.Core.Domain;

namespace GolfBrandSim.Core.Simulation;

/// <summary>
/// Rival brands bidding for the player's golfers. Golfers who play well attract bids; the player has one
/// week to match the bid in talks or the golfer leaves for the rival.
/// </summary>
public static class RivalBidService
{
    /// <summary>Renewal talks open this many weeks before a contract's last week.</summary>
    public const int RenewalWindowWeeks = 4;

    /// <summary>At most this many new bids arrive in one week, so the player is never swamped.</summary>
    public const int MaxBidsPerWeek = 1;

    // Chance a rival bids for a golfer this week, by how they just finished.
    private const double BaseChance = 0.015;
    private const double WinChance = 0.30;
    private const double TopFiveChance = 0.07;
    private const double TopTenChance = 0.03;

    /// <summary>
    /// Golfers whose bids went unanswered leave for the rival. Called at the start of a week's advance,
    /// before the tournament, so a lost golfer earns the player nothing that week.
    /// </summary>
    public static void ResolveUnansweredBids(GameState state)
    {
        foreach (var bid in state.RivalBids.Where(b => b.AnswerByWeek <= state.CurrentWeekNumber).ToList())
            LoseGolferToRival(state, bid);
    }

    /// <summary>Lets the golfer accept the rival's offer: their contract ends and the rival signs them.</summary>
    public static void LoseGolferToRival(GameState state, RivalBid bid)
    {
        state.RivalBids.Remove(bid);
        state.PlayerBrand.ReleaseGolfer(bid.GolferId, state.CurrentWeekNumber);
        state.NegotiationLockouts.Remove(bid.GolferId);

        var rival = state.CompetitorBrands.FirstOrDefault(b => b.Id == bid.RivalBrandId);
        if (rival is not null)
            CompetitorSponsorshipService.SignPoached(state, rival, bid.GolferId);

        var golfer = state.Golfers.FirstOrDefault(g => g.Id == bid.GolferId);
        state.Notices.Add($"{rival?.Name ?? "A RIVAL"} SIGNED {golfer?.FullName ?? "YOUR GOLFER"} AWAY FROM YOU".ToUpperInvariant());
    }

    /// <summary>
    /// After a tournament, rivals may bid for the player's golfers. Winners draw the most interest.
    /// Bids must be answered by <paramref name="answerByWeek"/> (the coming week).
    /// </summary>
    /// <param name="finishingPlaces">Each golfer's finishing place this week (missing = did not finish).</param>
    public static void MakeBids(GameState state, IReadOnlyDictionary<Guid, int> finishingPlaces, int answerByWeek, Random random)
    {
        if (state.CompetitorBrands.Count == 0)
            return;

        var candidates = state.PlayerBrand.Contracts
            .Where(c => c.IsActiveForWeek(answerByWeek))
            // A golfer about to be out of contract will just wait for free agency.
            .Where(c => c.EndWeek - answerByWeek + 1 > RenewalWindowWeeks)
            .Where(c => state.RivalBids.All(b => b.GolferId != c.GolferId))
            .Select(c => (c.GolferId, Place: finishingPlaces.TryGetValue(c.GolferId, out var place) ? place : int.MaxValue))
            .OrderBy(c => c.Place)
            .ToList();

        var made = 0;
        foreach (var (golferId, place) in candidates)
        {
            if (made >= MaxBidsPerWeek)
                break;

            var chance = BaseChance
                         + (place == 1 ? WinChance : 0)
                         + (place <= 5 ? TopFiveChance : 0)
                         + (place <= 10 ? TopTenChance : 0);
            if (random.NextDouble() >= chance)
                continue;

            var rival = PickRival(state.CompetitorBrands, random);
            var factor = 1.15m + (decimal)random.Next(0, 16) / 100m + (place == 1 ? 0.10m : 0m); // 15-40% above value
            state.RivalBids.Add(new RivalBid(golferId, rival.Id, factor, answerByWeek));

            var golfer = state.Golfers.FirstOrDefault(g => g.Id == golferId);
            state.Notices.Add($"{rival.Name} BID FOR {golfer?.FullName} - ANSWER IN MARKET".ToUpperInvariant());
            made++;
        }
    }

    /// <summary>Adds notices for deals that just ended or just entered the renewal window.</summary>
    public static void AddContractNotices(GameState state, int weekJustPlayed)
    {
        foreach (var contract in state.PlayerBrand.Contracts)
        {
            var name = state.Golfers.FirstOrDefault(g => g.Id == contract.GolferId)?.FullName.ToUpperInvariant() ?? "A GOLFER";

            if (contract.EndWeek == weekJustPlayed)
                state.Notices.Add($"{name}'S CONTRACT HAS ENDED");
            else if (contract.EndWeek - weekJustPlayed == RenewalWindowWeeks)
                state.Notices.Add($"{name}'S DEAL ENDS {SeasonCalendar.Describe(contract.EndWeek)} - RENEW IN MARKET");
        }
    }

    private static CompetitorBrand PickRival(IList<CompetitorBrand> rivals, Random random)
    {
        // More aggressive brands bid more often.
        var total = rivals.Sum(r => Math.Max(1, r.AggressionLevel));
        var roll = random.Next(0, total);
        foreach (var rival in rivals)
        {
            roll -= Math.Max(1, rival.AggressionLevel);
            if (roll < 0)
                return rival;
        }

        return rivals[^1];
    }
}
