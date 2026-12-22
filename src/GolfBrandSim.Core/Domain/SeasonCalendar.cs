namespace GolfBrandSim.Core.Domain;

/// <summary>
/// Weeks are counted within the current season (1-36). Dates stored for later, such as the last week of a deal, may run
/// past 36: week 40 is week 4 of next season. When a season ends every stored date moves back by one season.
/// </summary>
public static class SeasonCalendar
{
    public const int WeeksPerSeason = 36;

    /// <summary>"WEEK 12", "WEEK 04 NEXT SEASON", "WEEK 04 IN 2 SEASONS", "LAST SEASON".</summary>
    public static string Describe(int week, string prefix = "WEEK", string numberFormat = "0")
    {
        if (week <= 0)
        {
            var seasonsAgo = -week / WeeksPerSeason + 1;
            return seasonsAgo == 1 ? "LAST SEASON" : $"{seasonsAgo} SEASONS AGO";
        }

        var seasonsAhead = (week - 1) / WeeksPerSeason;
        var label = $"{prefix} {((week - 1) % WeeksPerSeason + 1).ToString(numberFormat)}";
        return seasonsAhead switch
        {
            0 => label,
            1 => $"{label} NEXT SEASON",
            _ => $"{label} IN {seasonsAhead} SEASONS"
        };
    }
}
