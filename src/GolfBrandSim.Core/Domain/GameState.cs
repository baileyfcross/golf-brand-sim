using GolfBrandSim.Core.Finance;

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

    public IReadOnlyList<Golfer> Golfers { get; }

    public SeasonSchedule SeasonSchedule { get; }

    public FinanceLedger FinanceLedger { get; }

    public SeasonStandings SeasonStandings { get; } = new();

    public IList<WeekSimulationResult> CompletedWeeks { get; } = new List<WeekSimulationResult>();

    public IList<CompetitorBrand> CompetitorBrands { get; } = new List<CompetitorBrand>();

    public IList<ContractOffer> RecentOffers { get; } = new List<ContractOffer>();

    /// <summary>Golfers who walked away from talks, and the week they will negotiate again.</summary>
    public IDictionary<Guid, int> NegotiationLockouts { get; } = new Dictionary<Guid, int>();

    /// <summary>Rival offers for the player's golfers that are waiting for an answer.</summary>
    public IList<RivalBid> RivalBids { get; } = new List<RivalBid>();

    /// <summary>News from the most recent week (lost golfers, new bids, expiring deals). Replaced every week.</summary>
    public IList<string> Notices { get; } = new List<string>();

    public int CurrentWeekNumber { get; private set; } = 1;

    public WeekSimulationResult? LastWeekResult { get; private set; }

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