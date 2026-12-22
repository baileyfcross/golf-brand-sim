using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Enums;
using GolfBrandSim.Core.Simulation;
using GolfBrandSim.Infrastructure.Seed;

namespace GolfBrandSim.Tests;

public sealed class NegotiationTests
{
    private static GameSession NewSession(int seed = 2026) =>
        InitialGameStateFactory.Create("HAGGLE", ProductCategory.Equipment, seed);

    private static IEnumerable<Golfer> FreeAgents(GameSession session) =>
        session.State.Golfers
            .Where(g => session.State.CompetitorBrands.All(c => !c.IsSponsoring(g.Id)))
            .OrderByDescending(g => g.Overall);

    /// <summary>An offer expressed as multiples of the market ask (share as a multiple of the max cut).</summary>
    private static ContractOffer Offer(Negotiation n, double retainer, double bonus, double share, int? weeks = null) =>
        new(Guid.NewGuid(), n.Golfer.Id,
            decimal.Round(n.Market.MinSigningBonus * (decimal)bonus, 0),
            decimal.Round(n.Market.MinWeeklyRetainer * (decimal)retainer, 0),
            decimal.Round(n.Market.MaxWinningsShare * (decimal)share, 3),
            weeks ?? n.Profile.PreferredDurationWeeks,
            n.Week);

    private static Negotiation StartWith(GameSession session, Golfer golfer)
    {
        Assert.True(session.TryStartNegotiation(golfer, out var negotiation, out var reason), reason);
        return negotiation!;
    }

    [Fact]
    public void Profile_IsDeterministic_WeightsSumToOne_AndAllPersonalitiesAppear()
    {
        var golfers = FictionalGolferSeedData.CreateGolfers();
        var again = FictionalGolferSeedData.CreateGolfers();

        var profiles = golfers.Select(NegotiationProfile.For).ToList();

        Assert.Equal(profiles, again.Select(NegotiationProfile.For));
        Assert.All(profiles, p => Assert.Equal(1.0, p.RetainerWeight + p.BonusWeight + p.ShareWeight + p.DurationWeight, 6));
        Assert.All(profiles, p => Assert.True(p.FloorDemand < p.OpeningDemand));
        Assert.Equal(Enum.GetValues<NegotiationPersonality>().ToHashSet(), profiles.Select(p => p.Personality).ToHashSet());
    }

    [Fact]
    public void OfferAtExactAsk_InRoundOne_GetsCounteredNotAccepted()
    {
        var session = NewSession();
        var n = StartWith(session, FreeAgents(session).First());
        var patienceBefore = n.Patience;

        Assert.True(session.TrySubmitOffer(n, Offer(n, 1.0, 1.0, 1.0), out _));

        Assert.Equal(NegotiationStatus.Open, n.Status);
        Assert.NotNull(n.Counter);
        Assert.True(n.Patience < patienceBefore);
        Assert.Equal(1, n.Round);
        Assert.Equal(2, n.History.Count); // opening line + reply
    }

    [Fact]
    public void Counter_MeetsDemand_AndNeverWorsensAnyTermForTheGolfer()
    {
        var session = NewSession();
        foreach (var golfer in FreeAgents(session).Take(25))
        {
            var n = StartWith(session, golfer);
            var offer = Offer(n, 0.85, 0.7, 1.1, 12);
            Assert.True(session.TrySubmitOffer(n, offer, out _));
            if (n.Status != NegotiationStatus.Open) continue;

            var counter = n.Counter!;
            Assert.True(n.Satisfaction(counter) >= n.CurrentDemand - 0.001,
                $"{golfer.FullName}: counter {n.Satisfaction(counter):F3} < demand {n.CurrentDemand:F3}");
            foreach (var term in Enum.GetValues<NegotiationTerm>())
                Assert.True(n.TermScore(term, counter) >= n.TermScore(term, offer) - 1e-9, $"{golfer.FullName}: {term} got worse");
        }
    }

    [Fact]
    public void AcceptingCounter_SignsTheGolferOnThoseTerms()
    {
        var session = NewSession();
        var golfer = FreeAgents(session).First();
        var n = StartWith(session, golfer);
        session.TrySubmitOffer(n, Offer(n, 1.0, 1.0, 1.0), out _);
        var counter = n.Counter!;
        var cashBefore = session.State.PlayerBrand.CashBalance;

        Assert.True(session.TryAcceptCounter(n, out _));

        Assert.Equal(NegotiationStatus.Signed, n.Status);
        Assert.NotNull(n.Grade);
        var contract = Assert.Single(session.State.PlayerBrand.Contracts, c => c.GolferId == golfer.Id);
        Assert.Equal(counter.WinningsShareRate, contract.WinningsShareRate);
        Assert.Equal(counter.WeeklyRetainer, contract.WeeklyRetainer);
        Assert.Equal(cashBefore - counter.SigningBonus, session.State.PlayerBrand.CashBalance);
    }

    [Fact]
    public void GenerousOffer_IsAcceptedImmediately_AndGradedOverpaid()
    {
        var session = NewSession();
        var n = StartWith(session, FreeAgents(session).First());

        Assert.True(session.TrySubmitOffer(n, Offer(n, 1.6, 1.6, 0.4), out _));

        Assert.Equal(NegotiationStatus.Signed, n.Status);
        Assert.Equal(DealGrade.Overpaid, n.Grade);
    }

    [Fact]
    public void Demand_DropsEachRejectedRound_TowardTheFloor()
    {
        var session = NewSession();
        var n = StartWith(session, FreeAgents(session).First());
        var demands = new List<double> { n.CurrentDemand };

        for (var round = 0; round < 4 && n.Status == NegotiationStatus.Open; round++)
        {
            session.TrySubmitOffer(n, Offer(n, 0.80 + round * 0.02, 0.8, 1.0), out _);
            demands.Add(n.CurrentDemand);
        }

        Assert.True(demands.Count >= 3);
        for (var i = 1; i < demands.Count; i++)
            Assert.True(demands[i] < demands[i - 1]);
        Assert.All(demands, d => Assert.True(d >= n.Profile.FloorDemand));
    }

    [Fact]
    public void Lowballing_CostsMorePatience_ThanAReasonableOffer()
    {
        var session = NewSession();
        var agents = FreeAgents(session).ToList();
        var lowball = StartWith(session, agents[0]);
        var fair = StartWith(session, agents[1]);

        session.TrySubmitOffer(lowball, Offer(lowball, 0.4, 0.4, 1.5), out _);
        session.TrySubmitOffer(fair, Offer(fair, 0.95, 0.95, 1.0), out _);

        Assert.True(lowball.MaxPatience - lowball.Patience > fair.MaxPatience - fair.Patience + 15);
        Assert.Equal(NegotiationMood.Insulted, lowball.Mood);
    }

    [Fact]
    public void RepeatingTheSameOffer_IsPenalizedAsStalling()
    {
        var session = NewSession();
        var agents = FreeAgents(session).ToList();
        var staller = StartWith(session, agents[0]);
        var mover = StartWith(session, agents[0 + 1]);

        session.TrySubmitOffer(staller, Offer(staller, 0.9, 0.9, 1.0), out _);
        session.TrySubmitOffer(mover, Offer(mover, 0.9, 0.9, 1.0), out _);
        var stallerBefore = staller.Patience;
        var moverBefore = mover.Patience;

        session.TrySubmitOffer(staller, Offer(staller, 0.9, 0.9, 1.0), out _);
        session.TrySubmitOffer(mover, Offer(mover, 0.95, 0.95, 1.0), out _);

        Assert.True(stallerBefore - staller.Patience >= moverBefore - mover.Patience + 5);
        Assert.StartsWith(NegotiationLines.Stalling, staller.History[^1].GolferLine);
    }

    [Fact]
    public void WalkingAway_LocksTheGolferOutForFourWeeks()
    {
        var session = NewSession();
        var golfer = FreeAgents(session).First();
        var n = StartWith(session, golfer);

        for (var i = 0; i < 20 && n.Status == NegotiationStatus.Open; i++)
            session.TrySubmitOffer(n, Offer(n, 0.3, 0.3, 1.8), out _);

        Assert.Equal(NegotiationStatus.WalkedAway, n.Status);
        Assert.Equal(NegotiationLines.WalkedAway, n.History[^1].GolferLine);
        Assert.Equal(1 + Negotiation.LockoutWeeks, session.State.NegotiationLockouts[golfer.Id]);

        // Same week: the ended talks come back (no patience reset).
        Assert.True(session.TryStartNegotiation(golfer, out var sameWeek, out _));
        Assert.Same(n, sameWeek);

        for (var week = 2; week <= Negotiation.LockoutWeeks; week++)
        {
            session.AdvanceWeek();
            // Rivals are quick to sign free agents; this test is only about the golfer's grudge.
            foreach (var rival in session.State.CompetitorBrands)
                rival.ReleaseGolfer(golfer.Id);
            Assert.False(session.TryStartNegotiation(golfer, out _, out var reason));
            Assert.Contains("WEEK 5", reason);
        }

        session.AdvanceWeek();
        if (session.State.CompetitorBrands.All(c => !c.IsSponsoring(golfer.Id)))
            Assert.True(session.TryStartNegotiation(golfer, out _, out _));
    }

    [Fact]
    public void ReopeningTalksInTheSameWeek_ResumesThem_AndANewWeekStartsFresh()
    {
        var session = NewSession();
        var golfer = FreeAgents(session).First();
        var n = StartWith(session, golfer);
        session.TrySubmitOffer(n, Offer(n, 0.9, 0.9, 1.0), out _);

        Assert.Same(n, StartWith(session, golfer));

        session.AdvanceWeek();
        if (session.State.CompetitorBrands.Any(c => c.IsSponsoring(golfer.Id))) return;

        var fresh = StartWith(session, golfer);
        Assert.NotSame(n, fresh);
        Assert.Equal(fresh.MaxPatience, fresh.Patience);
        Assert.Equal(0, fresh.Round);
    }

    [Fact]
    public void UnaffordableBonus_IsRefused_WithoutUsingARound()
    {
        var session = NewSession();
        var n = StartWith(session, FreeAgents(session).First());
        var offer = new ContractOffer(Guid.NewGuid(), n.Golfer.Id, session.State.PlayerBrand.CashBalance + 1m,
            n.Market.MinWeeklyRetainer, n.Market.MaxWinningsShare, 36, 1);

        Assert.False(session.TrySubmitOffer(n, offer, out var problem));
        Assert.Contains("AFFORD", problem);
        Assert.Equal(0, n.Round);
        Assert.Equal(n.MaxPatience, n.Patience);
    }

    [Fact]
    public void ReadingTheGolfer_CanLandAStealThroughTheTermsTheyIgnore()
    {
        // A Security golfer barely values the signing bonus but loves length:
        // pay a little more weekly, almost no bonus, at their preferred length.
        var session = NewSession();
        var golfer = FreeAgents(session).First(g => NegotiationProfile.For(g).Personality == NegotiationPersonality.Security);
        var n = StartWith(session, golfer);

        for (var round = 0; round < 8 && n.Status == NegotiationStatus.Open; round++)
            session.TrySubmitOffer(n, Offer(n, 1.08 + round * 0.02, 0.2, 1.0), out _);

        Assert.Equal(NegotiationStatus.Signed, n.Status);
        Assert.Equal(DealGrade.Steal, n.Grade);
    }

    [Fact]
    public void SignedOrBlockedGolfers_CannotBeNegotiatedWith()
    {
        var session = NewSession();
        var rivalGolferId = session.State.CompetitorBrands.SelectMany(c => c.SponsoredGolferIds).First();
        var rivalGolfer = session.State.Golfers.Single(g => g.Id == rivalGolferId);

        Assert.False(session.TryStartNegotiation(rivalGolfer, out _, out var reason));
        Assert.StartsWith("SIGNED WITH", reason);

        var golfer = FreeAgents(session).First();
        var n = StartWith(session, golfer);
        session.TrySubmitOffer(n, Offer(n, 1.6, 1.6, 0.4), out _);
        Assert.Equal(NegotiationStatus.Signed, n.Status);
        Assert.False(session.TrySubmitOffer(n, Offer(n, 1.0, 1.0, 1.0), out var problem));
        Assert.Equal("THESE TALKS ARE OVER", problem);
    }
}
