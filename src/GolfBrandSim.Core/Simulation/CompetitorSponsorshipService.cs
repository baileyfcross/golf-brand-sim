using GolfBrandSim.Core.Domain;

namespace GolfBrandSim.Core.Simulation;

/// <summary>
/// Simulates CPU competitor brands signing available free agents each week, and letting deals run out.
/// Uses seeded randomness for determinism.
/// </summary>
public sealed class CompetitorSponsorshipService
{
    private readonly Random _random;

    public CompetitorSponsorshipService(Random random)
    {
        _random = random;
    }

    public void ProcessWeek(GameState state)
    {
        var week = state.CurrentWeekNumber;

        var takenByPlayer = state.PlayerBrand.Contracts
            .Where(c => c.IsActiveForWeek(week))
            .Select(c => c.GolferId)
            .ToHashSet();

        var takenByCompetitors = state.CompetitorBrands
            .SelectMany(b => b.SponsoredGolferIds)
            .ToHashSet();

        // Free agents sorted best-first; competitors prefer top talent
        var available = state.Golfers
            .Where(g => !takenByPlayer.Contains(g.Id) && !takenByCompetitors.Contains(g.Id))
            .OrderByDescending(g => g.Overall)
            .ToList();

        if (available.Count == 0) return;

        foreach (var brand in state.CompetitorBrands)
        {
            if (available.Count == 0) return;
            if (brand.SponsoredGolferIds.Count >= RivalBrands.RosterSize(brand))
            {
                TryUpgrade(state, brand, available, week);
                continue;
            }

            // Chance of trying to sign someone this week: 24% to 40% with a full-ish roster, more with a thin one.
            var chance = 0.20 + brand.AggressionLevel * 0.04;
            if (brand.SponsoredGolferIds.Count < RivalBrands.RosterSize(brand) * 0.7)
                chance *= 1.6;
            if (_random.NextDouble() > chance)
                continue;

            // Prefer candidates from the top tier, but allow some randomness
            var candidateCount = Math.Min(6, available.Count);
            var chosenIndex = _random.Next(0, candidateCount);
            var chosen = available[chosenIndex];

            // Rivals pay a signing bonus and keep a cash reserve, so they can't hoard the whole field.
            var bonus = GolferMarketValueService.Calculate(chosen, state.SeasonStandings).MinSigningBonus;
            if (brand.Cash - bonus < BrandValueService.RivalSigningReserve)
                continue;

            brand.Cash -= bonus;
            brand.SignGolfer(chosen.Id, week + DealLength() - 1);
            available.RemoveAt(chosenIndex);
        }
    }

    /// <summary>Rivals bid for the player's golfers after a tournament (see <see cref="RivalBidService"/>).</summary>
    public void MakeBidsForPlayerGolfers(GameState state, IReadOnlyDictionary<Guid, int> finishingPlaces, int answerByWeek) =>
        RivalBidService.MakeBids(state, finishingPlaces, answerByWeek, _random);

    /// <summary>A full rival still wants a star: it may drop its weakest golfer to sign a much better free agent.</summary>
    private void TryUpgrade(GameState state, CompetitorBrand brand, List<Golfer> available, int week)
    {
        var target = available[0];
        var weakest = state.Golfers.Where(g => brand.IsSponsoring(g.Id)).MinBy(g => g.Overall);
        if (weakest is null || target.Overall < weakest.Overall + UpgradeMargin || _random.NextDouble() > brand.AggressionLevel * 0.04)
            return;

        var bonus = GolferMarketValueService.Calculate(target, state.SeasonStandings).MinSigningBonus;
        if (brand.Cash - bonus < BrandValueService.RivalSigningReserve)
            return;

        brand.Cash -= bonus;
        brand.ReleaseGolfer(weakest.Id);
        brand.SignGolfer(target.Id, week + DealLength() - 1);
        available.RemoveAt(0);
        available.Add(weakest);
        available.Sort((a, b) => b.Overall.CompareTo(a.Overall));
    }

    private const int UpgradeMargin = 8;

    /// <summary>Rival deals last between half a season and two seasons.</summary>
    private int DealLength() => _random.Next(18, 73);

    /// <summary>
    /// After a week, golfers whose rival deal just ended either re-sign or become free agents. They are free before the
    /// player's next turn and rivals only sign again after it, so the player always gets the first call.
    /// </summary>
    public void EndFinishedDeals(GameState state, int weekJustPlayed)
    {
        var golfers = state.Golfers.ToDictionary(g => g.Id);
        var freed = new List<Golfer>();
        foreach (var brand in state.CompetitorBrands)
        {
            foreach (var (golferId, endWeek) in brand.Deals.ToList())
            {
                if (endWeek is null)
                    // From an older save: give the deal an end, spread out so they don't all finish together.
                    brand.SignGolfer(golferId, weekJustPlayed + _random.Next(2, 60));
                else if (endWeek > weekJustPlayed)
                    continue;
                else if (_random.NextDouble() < RenewalChance)
                    brand.SignGolfer(golferId, weekJustPlayed + DealLength());
                else
                {
                    brand.ReleaseGolfer(golferId);
                    if (golfers.TryGetValue(golferId, out var golfer))
                        freed.Add(golfer);
                }
            }
        }

        // Only the names worth chasing make the news.
        foreach (var golfer in freed.Where(g => g.Overall >= NewsworthyOverall).OrderByDescending(g => g.Overall).Take(2))
            state.Notices.Add($"{golfer.FullName} ({golfer.Overall}) IS A FREE AGENT - RIVALS WILL MOVE FAST".ToUpperInvariant());
    }

    private const double RenewalChance = 0.45;
    private const int NewsworthyOverall = 74;

    /// <summary>A rival takes one of the player's golfers; if that overfills its roster, its weakest golfer is let go.</summary>
    public static void SignPoached(GameState state, CompetitorBrand rival, Guid golferId)
    {
        rival.SignGolfer(golferId, state.CurrentWeekNumber + SeasonCalendar.WeeksPerSeason - 1);
        if (rival.SponsoredGolferIds.Count <= RivalBrands.RosterSize(rival))
            return;

        var weakest = state.Golfers
            .Where(g => g.Id != golferId && rival.IsSponsoring(g.Id))
            .MinBy(g => g.Overall);
        if (weakest is not null)
            rival.ReleaseGolfer(weakest.Id);
    }

    /// <summary>
    /// Gives rivals most of a roster before the game starts, on deals already part-way through so golfers come back to
    /// the market a few at a time. Picks spread over the better half of the field, which leaves some good free agents.
    /// </summary>
    public void SeedInitialRosters(GameState state)
    {
        var available = state.Golfers.OrderByDescending(g => g.Overall).ToList();
        for (var round = 0; round < 9; round++)
        {
            foreach (var brand in state.CompetitorBrands)
            {
                if (round >= (int)Math.Round(RivalBrands.RosterSize(brand) * 0.8) || available.Count == 0)
                    continue;
                var index = _random.Next(0, Math.Min(40, available.Count));
                brand.SignGolfer(available[index].Id, _random.Next(4, 60));
                available.RemoveAt(index);
            }
        }
    }
}
