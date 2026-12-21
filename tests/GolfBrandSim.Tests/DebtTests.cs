using System.Text.Json.Nodes;
using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Enums;
using GolfBrandSim.Core.Simulation;
using GolfBrandSim.Game.App;
using GolfBrandSim.Infrastructure.Seed;

namespace GolfBrandSim.Tests;

public sealed class DebtTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"golfbrandsim-debt-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    private static GameSession NewSession(decimal? cash = null)
    {
        var session = InitialGameStateFactory.Create("DEBT", ProductCategory.Equipment, 2026);
        if (cash is { } amount)
            session.State.PlayerBrand.ApplyCashChange(amount - session.State.PlayerBrand.CashBalance);
        return session;
    }

    [Fact]
    public void EightWeeksBelowZero_IsBankruptcy_AndEndsTheGame()
    {
        var session = NewSession(-5_000_000m);
        for (var week = 1; week <= 7; week++)
        {
            session.AdvanceWeek();
            Assert.False(session.State.IsBankrupt);
        }

        Assert.Contains("1 WEEK LEFT", BankService.Warning(session.State));
        session.AdvanceWeek();

        Assert.True(session.State.IsBankrupt);
        Assert.False(session.CanAdvanceWeek);
        Assert.Throws<InvalidOperationException>(() => session.AdvanceWeek());
        Assert.NotNull(BankService.Borrow(session.State, 50_000m));
        Assert.False(session.TryStartNegotiation(session.State.Golfers[0], out _, out var reason));
        Assert.Contains("BANKRUPT", reason);
    }

    [Fact]
    public void OneWeekBackAboveZero_ClearsTheCount()
    {
        var session = NewSession(-5_000_000m);
        for (var week = 1; week <= 7; week++)
            session.AdvanceWeek();
        session.State.PlayerBrand.ApplyCashChange(9_000_000m);
        Assert.Contains("BACK ABOVE ZERO", BankService.Warning(session.State));

        session.AdvanceWeek();

        Assert.Equal(0, session.State.PlayerBrand.WeeksOverdrawn);
        Assert.Null(BankService.Warning(session.State));
    }

    [Fact]
    public void TheCountCarriesIntoANewSeason_ButABankruptBrandCannotStartOne()
    {
        var session = NewSession(9_000_000m);
        while (session.State.CurrentWeekNumber < 34)
            session.AdvanceWeek();
        session.State.PlayerBrand.ApplyCashChange(-50_000_000m);
        while (session.CanAdvanceWeek)
            session.AdvanceWeek();

        session.StartNextSeason();
        Assert.Equal(3, session.State.PlayerBrand.WeeksOverdrawn);

        var other = NewSession(9_000_000m);
        while (other.State.CurrentWeekNumber < 29)
            other.AdvanceWeek();
        other.State.PlayerBrand.ApplyCashChange(-50_000_000m);
        while (other.CanAdvanceWeek)
            other.AdvanceWeek();
        Assert.True(other.State is { IsSeasonComplete: true, IsBankrupt: true });
        Assert.Throws<InvalidOperationException>(() => other.StartNextSeason());
    }

    [Theory]
    [InlineData(50_000)]
    [InlineData(500_000)]
    public void ALoan_IsPaidOffInFull_OverItsTerm(int size)
    {
        var session = NewSession(5_000_000m);
        var state = session.State;
        Assert.Null(BankService.Borrow(state, size));
        Assert.Equal(5_000_000m + size, state.PlayerBrand.CashBalance);

        var paid = 0m;
        for (var week = 1; week <= BankService.LoanWeeks; week++)
        {
            Assert.Single(state.PlayerBrand.Loans);
            var result = session.AdvanceWeek();
            paid -= result.FinanceEntries.Where(e => e.Type == FinanceEntryType.Loan).Sum(e => e.Amount);
        }

        Assert.Empty(state.PlayerBrand.Loans);
        Assert.InRange(paid / size, 1.10m, 1.13m);
    }

    [Fact]
    public void Borrowing_ChangesNeitherBrandValueNorTheLimit_AndStopsAtTheLimit()
    {
        var state = NewSession(650_000m).State;
        var value = BrandValueService.PlayerValue(state);
        var limit = BankService.Limit(state);

        while (BankService.LoanSizes.Any(s => BankService.Borrow(state, s) is null)) { }

        Assert.True(BankService.Owed(state.PlayerBrand) > 0);
        Assert.True(BankService.Owed(state.PlayerBrand) <= limit);
        Assert.Equal(value, BrandValueService.PlayerValue(state));
        Assert.Equal(limit, BankService.Limit(state));
        Assert.True(state.PlayerBrand.Loans.Count <= BankService.MaxLoans);
        Assert.NotNull(BankService.Borrow(state, 1m));
        Assert.NotNull(BankService.Borrow(state, -50_000m));
    }

    [Fact]
    public void PayingOffEarly_TakesOnlyTheBalance_AndNeedsTheCash()
    {
        var state = NewSession(650_000m).State;
        BankService.Borrow(state, 100_000m);
        var loan = state.PlayerBrand.Loans[0];

        Assert.Null(BankService.Repay(state, loan));
        Assert.Equal(650_000m, state.PlayerBrand.CashBalance);
        Assert.NotNull(BankService.Repay(state, loan));

        BankService.Borrow(state, 100_000m);
        state.PlayerBrand.ApplyCashChange(-700_000m);
        Assert.NotNull(BankService.Repay(state, state.PlayerBrand.Loans[0]));
        Assert.Single(state.PlayerBrand.Loans);
    }

    [Fact]
    public void BelowZero_CostsInterest_AndTheBooksAddUp()
    {
        var session = NewSession(-1_000_000m);

        var result = session.AdvanceWeek();

        Assert.Equal(-20_000m, result.FinanceEntries.Single(e => e.Type == FinanceEntryType.Overdraft).Amount);
        Assert.Equal(-1_000_000m + result.NetCashChange, session.State.PlayerBrand.CashBalance);
        Assert.DoesNotContain(NewSession(0m).AdvanceWeek().FinanceEntries, e => e.Type == FinanceEntryType.Overdraft);
    }

    [Fact]
    public void LoansAndTheCount_AreSaved_AndABankruptSlotSaysSo()
    {
        var session = NewSession(650_000m);
        BankService.Borrow(session.State, 100_000m);
        session.State.PlayerBrand.ApplyCashChange(-6_000_000m);
        session.AdvanceWeek();
        var slots = new SaveSlots(_directory);
        slots.Store(1).Save(session);

        var brand = slots.Store(1).Load().Session!.State.PlayerBrand;
        Assert.Equal(session.State.PlayerBrand.Loans, brand.Loans);
        Assert.Equal(1, brand.WeeksOverdrawn);
        Assert.False(slots.Describe()[0].Bankrupt);

        while (session.CanAdvanceWeek)
            session.AdvanceWeek();
        slots.Store(1).Save(session);
        Assert.True(slots.Describe()[0].Bankrupt);
        Assert.True(slots.Store(1).Load().Session!.State.IsBankrupt);
    }

    [Fact]
    public void AnOlderSaveInDebt_GetsTheFullEightWeeks()
    {
        var session = NewSession(-3_000_000m);
        var store = new SaveSlots(_directory).Store(1);
        store.Save(session);
        var path = Path.Combine(_directory, "save-slot-1.json");
        var json = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        json["Version"] = 9;
        json["Brand"]!.AsObject().Remove("Loans");
        json["Brand"]!.AsObject().Remove("WeeksOverdrawn");
        File.WriteAllText(path, json.ToJsonString());

        var state = store.Load().Session!.State;

        Assert.False(state.IsBankrupt);
        Assert.Empty(state.PlayerBrand.Loans);
        Assert.Contains("8 WEEKS LEFT", BankService.Warning(state));
    }
}
