namespace GolfBrandSim.Core.Finance;

/// <summary>
/// A bank loan, paid back in equal weekly payments that cover the interest and some of what is owed.
/// <paramref name="Balance"/> is what paying it off today would cost.
/// </summary>
public sealed record Loan(decimal Amount, decimal Balance, decimal WeeklyPayment, int WeeksLeft);
