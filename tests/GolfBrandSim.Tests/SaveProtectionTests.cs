using System.Text.Json.Nodes;
using GolfBrandSim.Core.Enums;
using GolfBrandSim.Core.Simulation;
using GolfBrandSim.Game.App;
using GolfBrandSim.Game.Screens;
using GolfBrandSim.Infrastructure.Save;
using GolfBrandSim.Infrastructure.Seed;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace GolfBrandSim.Tests;

public sealed class SaveProtectionTests : IDisposable
{
    private static readonly Rectangle Frame = new(0, 0, 1600, 900);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"golfbrandsim-saves-{Guid.NewGuid():N}");
    private readonly SaveSlots _slots;

    public SaveProtectionTests() => _slots = new SaveSlots(_directory);

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    private string SlotPath(int slot) => Path.Combine(_directory, $"save-slot-{slot}.json");

    private static GameSession NewSession(string name = "TEST BRAND") =>
        InitialGameStateFactory.Create(name, ProductCategory.Equipment, 4242);

    /// <summary>Saves week 1, then week 2, so the slot has a save and a backup.</summary>
    private GameSession SaveTwoWeeks(int slot = 1)
    {
        var session = NewSession();
        _slots.Store(slot).Save(session);
        session.AdvanceWeek();
        _slots.Store(slot).Save(session);
        return session;
    }

    [Theory]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("not a save")]
    [InlineData("HALF")]
    public void ADamagedSave_FallsBackToTheSaveBeforeIt(string damage)
    {
        SaveTwoWeeks();
        var whole = File.ReadAllText(SlotPath(1));
        File.WriteAllText(SlotPath(1), damage == "HALF" ? whole[..(whole.Length / 2)] : damage);

        var result = _slots.Store(1).Load();

        Assert.Equal(SaveStatus.FromBackup, result.Status);
        Assert.Equal(1, result.Session!.State.CurrentWeekNumber);
    }

    [Fact]
    public void AMissingSave_FallsBackToTheBackup()
    {
        SaveTwoWeeks();
        File.Delete(SlotPath(1));

        Assert.True(_slots.AnySaves());
        Assert.Equal(SaveStatus.FromBackup, _slots.Store(1).Load().Status);
    }

    [Fact]
    public void SavingOverADamagedSave_KeepsTheGoodBackup()
    {
        SaveTwoWeeks();
        File.WriteAllText(SlotPath(1), "broken");
        var recovered = _slots.Store(1).Load().Session!;

        _slots.Store(1).Save(recovered);

        Assert.Equal(SaveStatus.Ready, _slots.Store(1).Load().Status);
        Assert.Equal("broken", File.ReadAllText(SlotPath(1) + ".damaged"));
        File.WriteAllText(SlotPath(1), "broken again");
        Assert.Equal(SaveStatus.FromBackup, _slots.Store(1).Load().Status);
    }

    [Fact]
    public void ADamagedSaveWithNoBackup_IsNotReportedAsEmpty()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(SlotPath(1), "broken");

        Assert.Equal(SaveStatus.Damaged, _slots.Store(1).Load().Status);
        Assert.Equal(SaveStatus.Empty, _slots.Store(2).Load().Status);
    }

    [Fact]
    public void AFailedSave_LeavesTheOldSaveAlone()
    {
        var session = SaveTwoWeeks();
        var before = File.ReadAllText(SlotPath(1));
        session.AdvanceWeek();

        using (File.Open(SlotPath(1), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Equal(SaveStatus.CannotOpen, _slots.Store(1).Load().Status);
            var error = Record.Exception(() => _slots.Store(1).Save(session));
            Assert.True(error is IOException or UnauthorizedAccessException);
        }

        Assert.Equal(before, File.ReadAllText(SlotPath(1)));
        Assert.False(File.Exists(SlotPath(1) + ".tmp"));
    }

    [Fact]
    public void ASaveFromANewerVersion_IsNotLoaded()
    {
        _slots.Store(1).Save(NewSession());
        var json = JsonNode.Parse(File.ReadAllText(SlotPath(1)))!;
        json["Version"] = SaveGameData.CurrentVersion + 1;
        File.WriteAllText(SlotPath(1), json.ToJsonString());

        Assert.Equal(SaveStatus.NewerVersion, _slots.Store(1).Load().Status);
    }

    [Fact]
    public void SlotsAreSeparate_AndDescribeWhatTheyHold()
    {
        _slots.Store(1).Save(NewSession("FIRST"));
        var third = NewSession("THIRD");
        third.AdvanceWeek();
        _slots.Store(3).Save(third);

        var info = _slots.Describe();

        Assert.Equal(["FIRST", "", "THIRD"], info.Select(i => i.BrandName));
        Assert.Equal([1, 0, 2], info.Select(i => i.Week));
        Assert.True(info[1].IsEmpty);
        Assert.NotNull(info[0].SavedAt);
    }

    private static InputState ClickRow(int row)
    {
        var at = SaveSlotScreen.RowBounds(Frame, row).Center;
        MouseState Mouse(ButtonState left) => new(at.X, at.Y, 0, left, 0, 0, 0, 0);
        return new InputState(default, default, Mouse(ButtonState.Pressed), Mouse(ButtonState.Released));
    }

    private static readonly InputState Escape = new(new KeyboardState(Keys.Escape), default, default, default);

    [Fact]
    public void ANewGame_AsksBeforeOverwriting_ButNotForAnEmptySlot()
    {
        _slots.Store(1).Save(NewSession());
        var screen = new SaveSlotScreen(_slots.Describe(), forNewGame: true);

        Assert.Equal(SaveSlotAction.None, screen.Update(ClickRow(0), Frame).Action);
        Assert.True(screen.IsConfirming);
        Assert.Equal(SaveSlotAction.None, screen.Update(ClickRow(2), Frame).Action); // KEEP IT
        Assert.False(screen.IsConfirming);

        Assert.Equal((SaveSlotAction.NewGame, 2), screen.Update(ClickRow(1), Frame));

        screen.Update(ClickRow(0), Frame);
        Assert.Equal((SaveSlotAction.NewGame, 1), screen.Update(ClickRow(3), Frame)); // OVERWRITE
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void DoubleClickingASlot_NeverOverwritesIt(int row)
    {
        _slots.Store(row + 1).Save(NewSession());
        var screen = new SaveSlotScreen(_slots.Describe(), forNewGame: true);

        screen.Update(ClickRow(row), Frame);

        Assert.Equal(SaveSlotAction.None, screen.Update(ClickRow(row), Frame).Action);
    }

    [Fact]
    public void ADamagedSlot_AlsoNeedsConfirming()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(SlotPath(1), "broken");
        var screen = new SaveSlotScreen(_slots.Describe(), forNewGame: true);

        screen.Update(ClickRow(0), Frame);

        Assert.True(screen.IsConfirming);
    }

    [Fact]
    public void Escape_ClosesTheQuestionFirst_ThenTheScreen()
    {
        _slots.Store(1).Save(NewSession());
        var screen = new SaveSlotScreen(_slots.Describe(), forNewGame: true);
        screen.Update(ClickRow(0), Frame);

        Assert.Equal(SaveSlotAction.None, screen.Update(Escape, Frame).Action);
        Assert.False(screen.IsConfirming);
        Assert.Equal(SaveSlotAction.Back, screen.Update(Escape, Frame).Action);
    }

    [Fact]
    public void Loading_OnlyWorksForSlotsWithAGame()
    {
        _slots.Store(1).Save(NewSession());
        var screen = new SaveSlotScreen(_slots.Describe(), forNewGame: false);

        Assert.Equal(SaveSlotAction.None, screen.Update(ClickRow(1), Frame).Action);
        Assert.Equal("SLOT 2 IS EMPTY", screen.Message);
        Assert.Equal((SaveSlotAction.Load, 1), screen.Update(ClickRow(0), Frame));
    }
}
