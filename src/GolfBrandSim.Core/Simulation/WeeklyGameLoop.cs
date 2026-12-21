using GolfBrandSim.Core.Design;
using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Enums;
using GolfBrandSim.Core.Finance;

namespace GolfBrandSim.Core.Simulation;

public sealed class WeeklyGameLoop
{
    private readonly ITournamentSimulator _tournamentSimulator;
    private readonly CompetitorSponsorshipService? _competitorSponsorshipService;

    public WeeklyGameLoop(
        ITournamentSimulator tournamentSimulator,
        CompetitorSponsorshipService? competitorSponsorshipService = null)
    {
        _tournamentSimulator = tournamentSimulator;
        _competitorSponsorshipService = competitorSponsorshipService;
    }

    public WeekSimulationResult Advance(GameState state)
    {
        if (state.IsSeasonComplete)
        {
            throw new InvalidOperationException("The season has already been completed.");
        }

        var weekNumber = state.CurrentWeekNumber;

        // Last week's news is replaced; then golfers whose rival bids went unanswered leave before playing.
        state.Notices.Clear();
        RivalBidService.ResolveUnansweredBids(state);
        foreach (var finished in state.PlayerBrand.Lab.AdvanceWeek())
            state.Notices.Add($"RESEARCH COMPLETE: {finished.Name}");

        _competitorSponsorshipService?.ProcessWeek(state);

        var tournament = state.SeasonSchedule.GetTournamentForWeek(weekNumber);
        // Sponsored golfers play the brand's equipment.
        var gear = ProductDemandService.GearFor(state.PlayerBrand, weekNumber);
        var tournamentResult = _tournamentSimulator.Simulate(tournament, state.Golfers, gear);
        var financeEntries = new List<FinanceEntry>();

        // Record standings before applying financials
        state.SeasonStandings.RecordResult(tournamentResult);

        var sponsorshipIncome = ApplySponsorshipIncome(state.PlayerBrand, tournamentResult, weekNumber, financeEntries);
        var productProfit = ApplyProductRevenue(state.PlayerBrand, tournamentResult, state, weekNumber, financeEntries);
        var operatingExpense = ApplyOperatingExpense(state.PlayerBrand, state.Golfers, weekNumber, financeEntries);
        operatingExpense += BrandValueService.AddPlayerOverhead(state.PlayerBrand, weekNumber, financeEntries);
        BrandValueService.ApplyWeek(state, tournamentResult, weekNumber);

        state.FinanceLedger.AddRange(financeEntries);

        var netCashChange = financeEntries.Sum(entry => entry.Amount);
        state.PlayerBrand.ApplyCashChange(netCashChange);

        RivalBidService.AddContractNotices(state, weekNumber);
        AwardFanPoints(state, tournamentResult, weekNumber);
        var places = tournamentResult.Standings
            .GroupBy(s => s.Golfer.Id)
            .ToDictionary(g => g.Key, g => g.First().Place);
        _competitorSponsorshipService?.MakeBidsForPlayerGolfers(state, places, weekNumber + 1);

        var result = new WeekSimulationResult(
            weekNumber,
            tournamentResult,
            productProfit,
            sponsorshipIncome,
            operatingExpense,
            netCashChange,
            state.PlayerBrand.CashBalance,
            financeEntries);

        state.RecordWeek(result);
        return result;
    }

    /// <summary>Fan points (for skin packs) from every finish by the brand's golfers.</summary>
    private static void AwardFanPoints(GameState state, TournamentResult result, int weekNumber)
    {
        var brand = state.PlayerBrand;
        var ours = brand.Contracts.Where(c => c.IsActiveForWeek(weekNumber)).Select(c => c.GolferId).ToHashSet();
        var points = result.Standings
            .Where(s => ours.Contains(s.Golfer.Id))
            .Sum(s => SkinCatalog.FanPointsFor(s, result.Tournament.IsMajor));
        if (points <= 0)
            return;

        brand.AddFanPoints(points);
        state.Notices.Add($"YOUR GOLFERS EARNED {points} FAN POINTS");
    }

    private static decimal ApplySponsorshipIncome(
        Brand brand,
        TournamentResult tournamentResult,
        int weekNumber,
        ICollection<FinanceEntry> financeEntries)
    {
        decimal total = 0m;

        foreach (var contract in brand.Contracts.Where(contract => contract.IsActiveForWeek(weekNumber)))
        {
            var standing = tournamentResult.Standings.FirstOrDefault(result => result.Golfer.Id == contract.GolferId);
            if (standing is null || standing.PrizeMoney <= 0m)
            {
                continue;
            }

            var share = contract.CalculateBrandShare(standing.PrizeMoney);
            financeEntries.Add(new FinanceEntry(
                weekNumber,
                FinanceEntryType.SponsorshipIncome,
                $"{standing.Golfer.FullName} PRIZE SHARE",
                share));

            total += share;
        }

        return total;
    }

    private static decimal ApplyProductRevenue(
        Brand brand,
        TournamentResult tournamentResult,
        GameState state,
        int weekNumber,
        ICollection<FinanceEntry> financeEntries)
    {
        // Products sell on the back of the brand's golfers: who they are, and how they just played.
        brand.SetBuzz(ProductDemandService.NextBuzz(brand, tournamentResult, weekNumber));
        var demand = ProductDemandService.GolferDemand(brand, state.Golfers, weekNumber);

        decimal total = 0m;
        foreach (var product in brand.Products.Where(p => p.IsActive))
        {
            decimal profit;
            string detail;
            if (product.Equipment is { } line)
            {
                var units = ProductDemandService.Units(line, weekNumber, demand);
                line.UnitsLastWeek = units;
                profit = ProductDemandService.Profit(line, units);
                detail = $"{product.Name} - {units} {ProductDemandService.UnitName(line.Type)} SOLD";
            }
            else
            {
                profit = product.CalculateWeeklyProfit((decimal)demand);
                detail = $"{product.Name} WEEKLY SALES";
            }

            financeEntries.Add(new FinanceEntry(weekNumber, FinanceEntryType.ProductRevenue, detail, profit));
            total += profit;
        }

        return total;
    }

    private static decimal ApplyOperatingExpense(Brand brand, IReadOnlyList<Golfer> golfers, int weekNumber, ICollection<FinanceEntry> financeEntries)
    {
        decimal total = 0m;
        var golferNames = golfers.ToDictionary(golfer => golfer.Id, golfer => golfer.FullName);

        foreach (var contract in brand.Contracts.Where(contract => contract.IsActiveForWeek(weekNumber)))
        {
            var retainer = -contract.WeeklyRetainer;
            financeEntries.Add(new FinanceEntry(
                weekNumber,
                FinanceEntryType.OperatingExpense,
                // Name the golfer, matching the "PRIZE SHARE" entries; every haggled deal is called "CUSTOM DEAL".
                $"{(golferNames.TryGetValue(contract.GolferId, out var name) ? name : contract.ContractName)} RETAINER",
                retainer));

            total += Math.Abs(retainer);
        }

        return total;
    }
}
