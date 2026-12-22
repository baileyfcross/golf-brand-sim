using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Enums;
using GolfBrandSim.Core.Simulation;
using GolfBrandSim.Infrastructure.Seed;

namespace GolfBrandSim.Tests;

public sealed class RivalBidAndRenewalTests
{
    private static GameSession NewSession(int seed = 2026) =>
        InitialGameStateFactory.Create("RENEWALS", ProductCategory.Equipment, seed);

    /// <summary>Signs the best free agent directly (no talks) on a contract of the given length.</summary>
    private static Golfer SignTopFreeAgent(GameSession session, int weeks)
    {
        var state = session.State;
        var golfer = state.Golfers
            .Where(g => state.CompetitorBrands.All(c => !c.IsSponsoring(g.Id)))
            .OrderByDescending(g => g.Overall)
            .First();
        var market = GolferMarketValueService.Calculate(golfer, state.SeasonStandings);
        var offer = new ContractOffer(Guid.NewGuid(), golfer.Id, market.MinSigningBonus,
            market.MinWeeklyRetainer, market.MaxWinningsShare, weeks, state.CurrentWeekNumber);
        Assert.True(state.PlayerBrand.SignGolferFromOffer(offer, state.CurrentWeekNumber));
        return golfer;
    }

    private static RivalBid AddBid(GameSession session, Golfer golfer, decimal factor = 1.25m)
    {
        var bid = new RivalBid(golfer.Id, session.State.CompetitorBrands[0].Id, factor, session.State.CurrentWeekNumber);
        session.State.RivalBids.Add(bid);
        return bid;
    }

    private static int ActiveContracts(GameSession session, Guid golferId) =>
        session.State.PlayerBrand.Contracts.Count(c => c.GolferId == golferId && c.IsActiveForWeek(session.State.CurrentWeekNumber));

    /// <summary>Plays generous offers until the golfer signs (or talks end).</summary>
    private static void SignInTalks(GameSession session, Negotiation n)
    {
        for (var i = 0; i < 6 && n.Status == NegotiationStatus.Open; i++)
        {
            var offer = new ContractOffer(Guid.NewGuid(), n.Golfer.Id,
                n.Market.MinSigningBonus * 1.3m, n.Market.MinWeeklyRetainer * 1.3m,
                n.Market.MaxWinningsShare * 0.7m, n.Profile.PreferredDurationWeeks, n.Week);
            Assert.True(session.TrySubmitOffer(n, offer, out var problem), problem);
        }
    }

    [Fact]
    public void OwnGolfer_OutsideRenewalWindow_IsBlocked()
    {
        var session = NewSession();
        var golfer = SignTopFreeAgent(session, 20);

        Assert.False(session.TryStartNegotiation(golfer, out _, out var reason));
        Assert.Contains("RENEWAL TALKS OPEN WEEK 17", reason);
    }

    [Fact]
    public void OwnGolfer_InRenewalWindow_RenewsOnNewTerms()
    {
        var session = NewSession();
        var golfer = SignTopFreeAgent(session, RivalBidService.RenewalWindowWeeks); // ends week 4: window is open now

        Assert.True(session.TryStartNegotiation(golfer, out var n, out var reason), reason);
        Assert.Equal(NegotiationKind.Renewal, n!.Kind);

        SignInTalks(session, n);

        Assert.Equal(NegotiationStatus.Signed, n.Status);
        Assert.Equal(1, ActiveContracts(session, golfer.Id));
        var contract = session.State.PlayerBrand.Contracts.Single(c => c.GolferId == golfer.Id);
        Assert.Equal(n.FinalTerms!.DurationWeeks, contract.EndWeek - contract.StartWeek + 1);
    }

    [Fact]
    public void RivalMatch_AsksForMoreThanMarketValue()
    {
        var session = NewSession();
        var golfer = SignTopFreeAgent(session, 30);
        AddBid(session, golfer, 1.25m);
        var market = GolferMarketValueService.Calculate(golfer, session.State.SeasonStandings);

        Assert.True(session.TryStartNegotiation(golfer, out var n, out var reason), reason);

        Assert.Equal(NegotiationKind.RivalMatch, n!.Kind);
        Assert.True(n.Market.MinWeeklyRetainer >= market.MinWeeklyRetainer * 1.25m);
        Assert.True(n.Market.MinSigningBonus >= market.MinSigningBonus * 1.25m);
        Assert.True(n.Market.MaxWinningsShare < market.MaxWinningsShare);
        Assert.Contains(session.State.CompetitorBrands[0].Name.ToUpperInvariant(), n.History[0].GolferLine);
    }

    [Fact]
    public void RivalMatch_Signed_KeepsGolferAndClearsBid()
    {
        var session = NewSession();
        var golfer = SignTopFreeAgent(session, 30);
        AddBid(session, golfer);

        Assert.True(session.TryStartNegotiation(golfer, out var n, out _));
        SignInTalks(session, n!);

        Assert.Equal(NegotiationStatus.Signed, n!.Status);
        Assert.Empty(session.State.RivalBids);
        Assert.Equal(1, ActiveContracts(session, golfer.Id));
        Assert.DoesNotContain(session.State.CompetitorBrands, b => b.IsSponsoring(golfer.Id));
    }

    [Fact]
    public void LetGolferGo_RivalSignsThem()
    {
        var session = NewSession();
        var golfer = SignTopFreeAgent(session, 30);
        AddBid(session, golfer);

        Assert.True(session.TryLetGolferGo(golfer.Id, out var problem), problem);

        Assert.Equal(0, ActiveContracts(session, golfer.Id));
        Assert.True(session.State.CompetitorBrands[0].IsSponsoring(golfer.Id));
        Assert.Empty(session.State.RivalBids);
        Assert.Contains(session.State.Notices, n => n.Contains(golfer.FullName.ToUpperInvariant()));
    }

    [Fact]
    public void UnansweredBid_GolferLeavesWhenWeekAdvances_AndEarnsNothing()
    {
        var session = NewSession();
        var golfer = SignTopFreeAgent(session, 30);
        AddBid(session, golfer);

        var result = session.AdvanceWeek();

        Assert.DoesNotContain(session.State.PlayerBrand.Contracts, c => c.GolferId == golfer.Id);
        Assert.True(session.State.CompetitorBrands[0].IsSponsoring(golfer.Id));
        Assert.DoesNotContain(result.FinanceEntries, e => e.Description.Contains(golfer.FullName));
        Assert.Contains(session.State.Notices, n => n.Contains("AWAY FROM YOU"));
    }

    [Fact]
    public void MakeBids_WinnersDrawBids_AtMostOnePerWeek_AndNeverForExpiringDeals()
    {
        var bidsForWinner = 0;
        for (var seed = 0; seed < 200; seed++)
        {
            var session = NewSession(seed % 5);
            var state = session.State;
            var winner = SignTopFreeAgent(session, 30);
            var expiring = state.Golfers.First(g => g.Id != winner.Id && state.CompetitorBrands.All(c => !c.IsSponsoring(g.Id)));
            var market = GolferMarketValueService.Calculate(expiring, state.SeasonStandings);
            state.PlayerBrand.SignGolferFromOffer(new ContractOffer(Guid.NewGuid(), expiring.Id, market.MinSigningBonus,
                market.MinWeeklyRetainer, market.MaxWinningsShare, 3, 1), 1);

            var places = new Dictionary<Guid, int> { [winner.Id] = 1, [expiring.Id] = 1 };
            RivalBidService.MakeBids(state, places, 2, new Random(seed));

            Assert.True(state.RivalBids.Count <= RivalBidService.MaxBidsPerWeek);
            Assert.DoesNotContain(state.RivalBids, b => b.GolferId == expiring.Id);
            Assert.All(state.RivalBids, b => Assert.InRange(b.BidFactor, 1.15m, 1.40m));
            bidsForWinner += state.RivalBids.Count(b => b.GolferId == winner.Id);
        }

        // A win gives roughly a 55% chance of a bid.
        Assert.InRange(bidsForWinner, 80, 140);
    }

    [Fact]
    public void AdvanceWeek_WarnsWhenRenewalWindowOpens()
    {
        var session = NewSession();
        var golfer = SignTopFreeAgent(session, RivalBidService.RenewalWindowWeeks + 1); // ends week 5

        session.AdvanceWeek();

        Assert.Contains(session.State.Notices, n => n.Contains("RENEW IN MARKET") && n.Contains(golfer.FullName.ToUpperInvariant()));
    }
}
