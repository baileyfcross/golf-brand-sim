using GolfBrandSim.Core.Finance;
using GolfBrandSim.Core.Simulation;

namespace GolfBrandSim.Core.Domain;

public sealed class GameState
{
    public GameState(Brand playerBrand, IReadOnlyList<Golfer> golfers, SeasonSchedule seasonSchedule, FinanceLedger financeLedger)
    {
        PlayerBrand = playerBrand;
        Golfers = golfers;
        SeasonSchedule = seasonSchedule;
        FinanceLedger = financeLedger;
    }

    public Brand PlayerBrand { get; }

    public IReadOnlyList<Golfer> Golfers { get; private set; }

    public SeasonSchedule SeasonSchedule { get; private set; }

    public FinanceLedger FinanceLedger { get; }

    public SeasonStandings SeasonStandings { get; private set; } = new();

    public IList<WeekSimulationResult> CompletedWeeks { get; } = new List<WeekSimulationResult>();

    public IList<CompetitorBrand> CompetitorBrands { get; } = new List<CompetitorBrand>();

    public IList<ContractOffer> RecentOffers { get; } = new List<ContractOffer>();

    /// <summary>Golfers who walked away from talks, and the week they will negotiate again.</summary>
    public IDictionary<Guid, int> NegotiationLockouts { get; } = new Dictionary<Guid, int>();

    /// <summary>Rival offers for the player's golfers that are waiting for an answer.</summary>
    public IList<RivalBid> RivalBids { get; } = new List<RivalBid>();

    /// <summary>News from the most recent week (lost golfers, new bids, expiring deals). Replaced every week.</summary>
    public IList<string> Notices { get; } = new List<string>();

    /// <summary>Finished seasons, oldest first.</summary>
    public IList<SeasonRecord> History { get; } = new List<SeasonRecord>();

    public int CurrentWeekNumber { get; private set; } = 1;

    /// <summary>
    /// Weeks since the game began. Products are dated on this count, not the season's, because the tour standard they are
    /// measured against keeps rising from one season to the next.
    /// </summary>
    public int TotalWeek => SeasonStartWeek + CurrentWeekNumber;

    /// <summary>Weeks played before this season.</summary>
    public int SeasonStartWeek => History.Count * SeasonCalendar.WeeksPerSeason;

    public WeekSimulationResult? LastWeekResult { get; private set; }

    /// <summary>The brand stayed below zero for too long. The game is over: nothing can be played or started.</summary>
    public bool IsBankrupt => PlayerBrand.WeeksOverdrawn >= BankService.WeeksToRecover;

    public bool IsSeasonComplete => CurrentWeekNumber > SeasonSchedule.Tournaments.Count;

    public Tournament? NextTournament =>
        IsSeasonComplete ? null : SeasonSchedule.GetTournamentForWeek(CurrentWeekNumber);

    public void RecordWeek(WeekSimulationResult result)
    {
        CompletedWeeks.Add(result);
        LastWeekResult = result;
        CurrentWeekNumber++;
    }

    /// <summary>
    /// Moves on to a new season (see <see cref="Simulation.SeasonRollover"/>): new schedule, field and standings, and every
    /// stored date moves back by one season. Anything belonging to golfers in <paramref name="retired"/> is dropped.
    /// </summary>
    public void StartNextSeason(SeasonRecord finished, SeasonSchedule schedule, IReadOnlyList<Golfer> golfers, IReadOnlySet<Guid> retired)
    {
        if (!IsSeasonComplete)
            throw new InvalidOperationException("The season is still being played.");

        const int season = SeasonCalendar.WeeksPerSeason;
        History.Add(finished);
        SeasonSchedule = schedule;
        Golfers = golfers;
        SeasonStandings = new SeasonStandings();
        CompletedWeeks.Clear();
        LastWeekResult = null;
        CurrentWeekNumber = 1;
        Notices.Clear();
        RecentOffers.Clear();

        PlayerBrand.StartNextSeason(retired);
        foreach (var rival in CompetitorBrands)
            rival.StartNextSeason(retired);

        foreach (var (golferId, week) in NegotiationLockouts.ToList())
        {
            NegotiationLockouts.Remove(golferId);
            if (week - season > 1 && !retired.Contains(golferId))
                NegotiationLockouts[golferId] = week - season;
        }

        var bids = RivalBids.Where(b => !retired.Contains(b.GolferId)).ToList();
        RivalBids.Clear();
        foreach (var bid in bids)
            RivalBids.Add(bid with { AnswerByWeek = Math.Max(1, bid.AnswerByWeek - season) });
    }

    /// <summary>
    /// Restores week progress from a save. Full week history is not persisted, so
    /// <see cref="CompletedWeeks"/> stays empty; only the most recent result (if any) is kept.
    /// </summary>
    public void RestoreProgress(int currentWeekNumber, WeekSimulationResult? lastWeekResult)
    {
        if (CompletedWeeks.Count > 0 || CurrentWeekNumber != 1)
            throw new InvalidOperationException("Progress can only be restored on a fresh game state.");

        if (currentWeekNumber < 1 || currentWeekNumber > SeasonSchedule.Tournaments.Count + 1)
            throw new ArgumentOutOfRangeException(nameof(currentWeekNumber));

        CurrentWeekNumber = currentWeekNumber;
        LastWeekResult = lastWeekResult;
    }
}