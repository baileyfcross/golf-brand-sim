using GolfBrandSim.Core.Domain;
using System.Globalization;
using GolfBrandSim.Core.Enums;

namespace GolfBrandSim.Game.UI;

public static class Formatters
{
    /// <summary>Short money: 950, 25K, 1.4M, 14M, -6K. Millions keep one decimal place, dropped when it is zero.</summary>
    public static string Money(decimal amount)
    {
        var absolute = Math.Abs(amount);
        var prefix = amount < 0 ? "-" : string.Empty;

        // Round to thousands first, so 999,600 reads 1M rather than 1000K.
        var thousands = decimal.Round(absolute / 1_000m, 0, MidpointRounding.AwayFromZero);
        if (thousands >= 1_000m)
        {
            var millions = decimal.Round(absolute / 1_000_000m, 1, MidpointRounding.AwayFromZero);
            return $"{prefix}{millions.ToString("0.#", CultureInfo.InvariantCulture)}M";
        }

        if (absolute >= 1_000m)
        {
            return $"{prefix}{thousands:0}K";
        }

        return $"{prefix}{decimal.Round(absolute, 0, MidpointRounding.AwayFromZero):0}";
    }

    /// <summary>A rate as a percentage: 0.06 -> "6%".</summary>
    public static string Percent(decimal value)
    {
        return $"{decimal.Round(value * 100m, 0, MidpointRounding.AwayFromZero):0}%";
    }

    /// <summary>
    /// Readable ledger label. Display only: the enum names themselves are left alone because saves store them.
    /// </summary>
    public static string LedgerType(FinanceEntryType type) => type switch
    {
        FinanceEntryType.Capital => "STARTING CASH",
        FinanceEntryType.ProductRevenue => "PRODUCT SALES",
        FinanceEntryType.SponsorshipIncome => "PRIZE SHARE",
        FinanceEntryType.OperatingExpense => "RETAINER",
        FinanceEntryType.ResearchUnlock => "RESEARCH",
        FinanceEntryType.Overhead => "RUNNING COSTS",
        FinanceEntryType.Loan => "BANK LOAN",
        FinanceEntryType.DealEnded => "DEAL ENDED",
        FinanceEntryType.Overdraft => "DEBT INTEREST",
        _ => type.ToString().ToUpperInvariant()
    };

    /// <summary>1 -> "1ST", 2 -> "2ND", 11 -> "11TH".</summary>
    public static string Ordinal(int number)
    {
        var suffix = (number % 100) is 11 or 12 or 13
            ? "TH"
            : (number % 10) switch { 1 => "ST", 2 => "ND", 3 => "RD", _ => "TH" };
        return $"{number}{suffix}";
    }

    /// <summary>"WK 07"; a week past the season's end reads "WK 07 NEXT SEASON" (see <see cref="SeasonCalendar"/>).</summary>
    public static string WeekLabel(int weekNumber) => SeasonCalendar.Describe(weekNumber, "WK", "00");
}