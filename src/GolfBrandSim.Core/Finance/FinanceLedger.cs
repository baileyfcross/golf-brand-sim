namespace GolfBrandSim.Core.Finance;

public sealed class FinanceLedger
{
    private readonly List<FinanceEntry> _entries = new();

    public IReadOnlyList<FinanceEntry> Entries => _entries;

    public void Add(FinanceEntry entry)
    {
        _entries.Add(entry);
    }

    public void AddRange(IEnumerable<FinanceEntry> entries)
    {
        _entries.AddRange(entries);
    }

    /// <summary>Closes the books on a season: only the cash brought forward starts the new one.</summary>
    public void StartNewSeason(FinanceEntry opening)
    {
        _entries.Clear();
        _entries.Add(opening);
    }

    public decimal GetNetForWeek(int weekNumber)
    {
        return _entries.Where(entry => entry.WeekNumber == weekNumber).Sum(entry => entry.Amount);
    }
}