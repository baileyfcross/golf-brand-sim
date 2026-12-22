using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Enums;
using GolfBrandSim.Core.Finance;

namespace GolfBrandSim.Core.Simulation;

/// <summary>What happened between seasons, for the news screen.</summary>
public sealed record OffSeasonNews(
    int NewYear,
    IReadOnlyList<Golfer> LostToRetirement,
    IReadOnlyList<(Golfer Before, Golfer After)> YourGolfers,
    IReadOnlyList<Golfer> OtherRetirements,
    int Rookies);

/// <summary>
/// Closes a finished season and opens the next one. The game has no end: cash, products, designs, research, skins and
/// running deals all carry on, golfers age, some retire, and rookies take their places.
/// </summary>
public static class SeasonRollover
{
    /// <summary>The finished (or current) season so far, as it will appear in the history.</summary>
    public static SeasonRecord Summarize(GameState state)
    {
        var top = state.SeasonStandings.GetRankedList().FirstOrDefault().Stats;
        var champion = top is null ? null : state.Golfers.FirstOrDefault(g => g.Id == top.GolferId);
        var brand = state.PlayerBrand;
        // Week 0 holds the cash the season opened with.
        var opening = state.FinanceLedger.Entries.Where(e => e.WeekNumber == 0).Sum(e => e.Amount);
        return new SeasonRecord(state.SeasonSchedule.Year, champion?.FullName ?? "", top?.Points ?? 0,
            brand.SeasonWins, brand.SeasonMajors, brand.SeasonTopTens, brand.CashBalance - opening, BrandValueService.PlayerValue(state));
    }

    public static OffSeasonNews Start(GameState state, ISeasonGenerator generator, Random random)
    {
        if (!state.IsSeasonComplete)
            throw new InvalidOperationException("The season is still being played.");
        if (state.IsBankrupt)
            throw new InvalidOperationException("The brand is bankrupt.");

        var record = Summarize(state);
        var ours = state.PlayerBrand.Contracts
            .Where(c => c.EndWeek > SeasonCalendar.WeeksPerSeason)
            .Select(c => c.GolferId)
            .ToHashSet();

        var golfers = new List<Golfer>();
        var retired = new List<Golfer>();
        var changes = new List<(Golfer, Golfer)>();
        foreach (var golfer in state.Golfers)
        {
            state.SeasonStandings.Stats.TryGetValue(golfer.Id, out var stats);
            var older = GolferDevelopment.NextSeason(golfer, stats, random);
            if (GolferDevelopment.Retires(older, random))
            {
                retired.Add(golfer);
                continue;
            }

            golfers.Add(older);
            if (ours.Contains(golfer.Id))
                changes.Add((golfer, older));
        }

        // A name stays taken for a while: retired golfers of this winter are still in the news.
        var names = state.Golfers.Select(g => g.FullName).ToHashSet();
        for (var i = 0; i < retired.Count; i++)
            golfers.Add(RookieGenerator.Create(names, random));

        var gone = retired.Select(g => g.Id).ToHashSet();
        var year = state.SeasonSchedule.Year + 1;
        state.StartNextSeason(record, generator.Generate(year, golfers.Count), golfers, gone);
        state.FinanceLedger.StartNewSeason(new FinanceEntry(0, FinanceEntryType.Capital, "BROUGHT FORWARD", state.PlayerBrand.CashBalance));

        var news = new OffSeasonNews(year,
            retired.Where(g => ours.Contains(g.Id)).ToList(),
            changes,
            retired.Where(g => !ours.Contains(g.Id)).OrderByDescending(g => g.Popularity).ToList(),
            retired.Count);
        AddNotices(state, news);
        return news;
    }

    private static void AddNotices(GameState state, OffSeasonNews news)
    {
        foreach (var golfer in news.LostToRetirement)
            state.Notices.Add($"{golfer.FullName} HAS LEFT THE TOUR - THEIR DEAL WITH YOU IS OVER".ToUpperInvariant());
        state.Notices.Add($"THE {news.NewYear} SEASON BEGINS: {news.Rookies} ROOKIES JOIN THE TOUR");
    }
}
