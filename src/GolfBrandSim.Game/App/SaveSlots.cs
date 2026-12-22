namespace GolfBrandSim.Game.App;

/// <summary>The fixed set of save slots, one file each. Slot numbers start at 1.</summary>
public sealed class SaveSlots
{
    public const int Count = 3;

    private readonly string _directory;

    public SaveSlots(string? directory = null)
    {
        _directory = directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GolfBrandSim");
    }

    public SaveGameStore Store(int slot)
    {
        if (slot is < 1 or > Count)
            throw new ArgumentOutOfRangeException(nameof(slot));

        return new SaveGameStore(Path.Combine(_directory, $"save-slot-{slot}.json"));
    }

    public bool AnySaves() => Enumerable.Range(1, Count).Any(slot => Store(slot).HasSaveFile());

    /// <summary>What is in each slot, in slot order. Opens every save, so call it when the menu opens, not every frame.</summary>
    public IReadOnlyList<SaveSlotInfo> Describe() => Enumerable.Range(1, Count).Select(Describe).ToList();

    private SaveSlotInfo Describe(int slot)
    {
        var store = Store(slot);
        var result = store.Load();
        var state = result.Session?.State;
        return new SaveSlotInfo(slot, result.Status, state?.PlayerBrand.Name ?? "", state?.CurrentWeekNumber ?? 0,
            state?.IsSeasonComplete ?? false, store.SavedAt(result.Status), state?.SeasonSchedule.Year ?? 0, state?.IsBankrupt ?? false);
    }
}

public sealed record SaveSlotInfo(int Slot, SaveStatus Status, string BrandName, int Week, bool SeasonComplete, DateTime? SavedAt, int Year, bool Bankrupt = false)
{
    public bool IsEmpty => Status == SaveStatus.Empty;

    public bool CanLoad => Status is SaveStatus.Ready or SaveStatus.FromBackup;
}
