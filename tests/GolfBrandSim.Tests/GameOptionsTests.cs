using GolfBrandSim.Game.App;

namespace GolfBrandSim.Tests;

/// <summary>Settings are kept between launches, and a bad settings file never stops the game.</summary>
public sealed class GameOptionsTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"options-{Guid.NewGuid():N}", "options.json");

    public void Dispose()
    {
        var folder = Path.GetDirectoryName(_path)!;
        if (Directory.Exists(folder))
            Directory.Delete(folder, true);
    }

    [Fact]
    public void SavedOptions_LoadBackTheSame()
    {
        var options = new GameOptions
        {
            ResolutionIndex = 4,
            WindowMode = WindowMode.Fullscreen,
            MasterVolume = 0.5f,
            MusicVolume = 0.25f,
            SfxVolume = 0.1f,
            ReducedEffects = true
        };
        options.Save(_path);

        var loaded = GameOptions.Load(_path);
        Assert.Equal(4, loaded.ResolutionIndex);
        Assert.Equal(WindowMode.Fullscreen, loaded.WindowMode);
        Assert.Equal(0.5f, loaded.MasterVolume);
        Assert.Equal(0.25f, loaded.MusicVolume);
        Assert.Equal(0.1f, loaded.SfxVolume);
        Assert.True(loaded.ReducedEffects);
    }

    [Fact]
    public void MissingOrCorruptFile_GivesTheDefaults()
    {
        Assert.Equal(WindowMode.Windowed, GameOptions.Load(_path).WindowMode);

        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, "{ not json");
        var loaded = GameOptions.Load(_path);
        Assert.Equal(new GameOptions().ResolutionIndex, loaded.ResolutionIndex);
        Assert.Equal(WindowMode.Windowed, loaded.WindowMode);
    }

    [Fact]
    public void OutOfRangeValues_AreClampedToSomethingValid()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, "{\"ResolutionIndex\":99,\"WindowMode\":7}");

        var loaded = GameOptions.Load(_path);
        Assert.Equal(GameOptions.SupportedResolutions.Length - 1, loaded.ResolutionIndex);
        Assert.Equal(WindowMode.Windowed, loaded.WindowMode);
        Assert.Equal(GameOptions.SupportedResolutions[^1], loaded.SelectedResolution);
    }
}
