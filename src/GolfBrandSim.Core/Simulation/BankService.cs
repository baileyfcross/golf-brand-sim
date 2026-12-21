using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Enums;
using GolfBrandSim.Core.Finance;

namespace GolfBrandSim.Core.Simulation;

/// <summary>
/// Borrowing and running out of money. Loans are cheap, optional and limited by what the brand is worth. Cash below
/// zero is an overdraft: it costs more, and a brand that ends too many weeks in a row there goes bankrupt.
/// </summary>
public static class BankService
{
    /// <summary>Weeks in a row a brand can end below zero; at the end of the last one it is bankrupt.</summary>
    public const int WeeksToRecover = 8;

    public const int LoanWeeks = SeasonCalendar.WeeksPerSeason;
    public const int MaxLoans = 3;

    /// <summary>About 11% of the loan over its full term.</summary>
    public const decimal LoanWeeklyRate = 0.006m;
    public const decimal OverdraftWeeklyRate = 0.02m;

    /// <summary>The bank lends up to this share of brand value (which already counts loans against the brand).</summary>
    public const decimal LimitShareOfValue = 0.5m;
    public const decimal MaxDebt = 2_000_000m;

    public static readonly IReadOnlyList<decimal> LoanSizes = [50_000m, 100_000m, 250_000m, 500_000m];

    public static decimal Owed(Brand brand) => brand.Loans.Sum(l => l.Balance);

    /// <summary>The most the brand may owe in loans. Borrowing doesn't raise it: the cash and the debt cancel out.</summary>
    public static decimal Limit(GameState state)
    {
        var limit = Math.Clamp(BrandValueService.PlayerValue(state) * LimitShareOfValue, 0m, MaxDebt);
        return Math.Floor(limit / 10_000m) * 10_000m;
    }

    public static decimal WeeklyPayment(decimal amount)
    {
        var rate = (double)LoanWeeklyRate;
        return Math.Ceiling(amount * (decimal)(rate / (1 - Math.Pow(1 + rate, -LoanWeeks))));
    }

    /// <summary>Why the bank won't lend this amount, or null if it will.</summary>
    public static string? WhyNotBorrow(GameState state, decimal amount)
    {
        if (state.IsBankrupt)
            return "THE BRAND IS BANKRUPT";
        if (!LoanSizes.Contains(amount))
            return "THE BANK DOESN'T OFFER THAT LOAN";
        if (state.PlayerBrand.Loans.Count >= MaxLoans)
            return $"{MaxLoans} LOANS AT A TIME IS THE LIMIT";
        return Owed(state.PlayerBrand) + amount > Limit(state) ? "OVER YOUR BORROWING LIMIT" : null;
    }

    /// <summary>Takes out a loan. Returns why it was refused, or null.</summary>
    public static string? Borrow(GameState state, decimal amount)
    {
        if (WhyNotBorrow(state, amount) is { } reason)
            return reason;

        state.PlayerBrand.Loans.Add(new Loan(amount, amount, WeeklyPayment(amount), LoanWeeks));
        Record(state, "LOAN TAKEN OUT", amount);
        return null;
    }

    /// <summary>Pays off a whole loan early, saving its remaining interest. Returns why it couldn't be, or null.</summary>
    public static string? Repay(GameState state, Loan loan)
    {
        var brand = state.PlayerBrand;
        if (state.IsBankrupt)
            return "THE BRAND IS BANKRUPT";
        if (!brand.Loans.Contains(loan))
            return "THAT LOAN IS ALREADY PAID OFF";
        if (brand.CashBalance < loan.Balance)
            return "NOT ENOUGH CASH TO PAY IT OFF";

        brand.Loans.Remove(loan);
        Record(state, "LOAN PAID OFF", -loan.Balance);
        return null;
    }

    /// <summary>Adds the week's loan payments and overdraft interest to the books. Returns what they cost.</summary>
    public static decimal AddWeeklyCharges(Brand brand, int weekNumber, ICollection<FinanceEntry> entries)
    {
        var payments = 0m;
        for (var i = brand.Loans.Count - 1; i >= 0; i--)
        {
            var loan = brand.Loans[i];
            var due = loan.Balance + decimal.Round(loan.Balance * LoanWeeklyRate, 0);
            var payment = loan.WeeksLeft <= 1 ? due : Math.Min(due, loan.WeeklyPayment);
            payments += payment;
            if (due - payment <= 0m)
                brand.Loans.RemoveAt(i);
            else
                brand.Loans[i] = loan with { Balance = due - payment, WeeksLeft = loan.WeeksLeft - 1 };
        }

        if (payments > 0m)
            entries.Add(new FinanceEntry(weekNumber, FinanceEntryType.Loan, "LOAN PAYMENTS", -payments));

        var interest = brand.CashBalance < 0m ? decimal.Round(-brand.CashBalance * OverdraftWeeklyRate, 0) : 0m;
        if (interest > 0m)
            entries.Add(new FinanceEntry(weekNumber, FinanceEntryType.Overdraft, "INTEREST ON CASH BELOW ZERO", -interest));

        return payments + interest;
    }

    /// <summary>The cash warning to show the player, or null when there is nothing to worry about.</summary>
    public static string? Warning(GameState state)
    {
        var brand = state.PlayerBrand;
        if (state.IsBankrupt)
            return "THE BRAND IS BANKRUPT";

        var left = WeeksToRecover - brand.WeeksOverdrawn;
        if (brand.CashBalance < 0m)
            return $"CASH BELOW ZERO: {left} WEEK{(left == 1 ? "" : "S")} LEFT TO RECOVER";
        return brand.WeeksOverdrawn > 0 ? "BACK ABOVE ZERO: STAY THERE THIS WEEK" : null;
    }

    private static void Record(GameState state, string description, decimal amount)
    {
        state.PlayerBrand.ApplyCashChange(amount);
        var week = Math.Min(state.CurrentWeekNumber, SeasonCalendar.WeeksPerSeason);
        state.FinanceLedger.Add(new FinanceEntry(week, FinanceEntryType.Loan, description, amount));
    }
}
