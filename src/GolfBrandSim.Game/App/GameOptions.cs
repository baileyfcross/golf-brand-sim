using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Xna.Framework;

namespace GolfBrandSim.Game.App;

public sealed class GameOptions
{
    public static readonly Point[] SupportedResolutions =
    [
        new Point(1280, 720),
        new Point(1366, 768),
        new Point(1440, 900),
        new Point(1600, 900),
        new Point(1920, 1080)
    ];

    public int ResolutionIndex { get; set; } = 2;

    public WindowMode WindowMode { get; set; } = WindowMode.Windowed;

    public float MasterVolume { get; set; } = 0.85f;

    public float MusicVolume { get; set; } = 0.75f;

    public float SfxVolume { get; set; } = 0.80f;

    /// <summary>Tone down screen shake, flashes and particles.</summary>
    public bool ReducedEffects { get; set; }

    [JsonIgnore]
    public Point SelectedResolution => SupportedResolutions[Math.Clamp(ResolutionIndex, 0, SupportedResolutions.Length - 1)];

    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GolfBrandSim", "options.json");

    /// <summary>Reads saved options; a missing or unreadable file gives the defaults.</summary>
    public static GameOptions Load(string path)
    {
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<GameOptions>(File.ReadAllText(path)) is { } loaded)
            {
                loaded.ResolutionIndex = Math.Clamp(loaded.ResolutionIndex, 0, SupportedResolutions.Length - 1);
                if (!Enum.IsDefined(loaded.WindowMode))
                    loaded.WindowMode = WindowMode.Windowed;
                return loaded;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
        }

        return new GameOptions();
    }

    /// <summary>Writes the options. Failing to save settings should never stop the game.</summary>
    public void Save(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(this));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    public void NextResolution()
    {
        ResolutionIndex = (ResolutionIndex + 1) % SupportedResolutions.Length;
    }

    public void PreviousResolution()
    {
        ResolutionIndex = (ResolutionIndex - 1 + SupportedResolutions.Length) % SupportedResolutions.Length;
    }
}