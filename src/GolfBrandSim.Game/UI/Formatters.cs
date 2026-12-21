using GolfBrandSim.Core.Enums;

namespace GolfBrandSim.Game.UI;

public static class Formatters
{
    public static string Money(decimal amount)
    {
        var absolute = Math.Abs(amount);
        var prefix = amount < 0 ? "-" : string.Empty;

        if (absolute >= 1_000_000m && absolute % 1_000_000m == 0)
        {
            return $"{prefix}{absolute / 1_000_000m:0}M";
        }

        if (absolute >= 1_000m)
        {
            return $"{prefix}{decimal.Round(absolute / 1_000m, 0, MidpointRounding.AwayFromZero):0}K";
        }

        return $"{prefix}{decimal.Round(absolute, 0, MidpointRounding.AwayFromZero):0}";
    }

    public static string Percent(decimal value)
    {
        return $"{decimal.Round(value * 100m, 0, MidpointRounding.AwayFromZero):0} PCT";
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

    public static string WeekLabel(int weekNumber)
    {
        return $"WK {weekNumber:00}";
    }
}