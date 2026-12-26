using System.Text.Json;
using Launcher.Core;

namespace Launcher.Infrastructure;

public sealed class SettingsService : ILauncherSettings
{
    private readonly LauncherPaths paths;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public SettingsService(LauncherPaths paths)
    {
        this.paths = paths;
    }

    public LauncherPreferences Load()
    {
        try
        {
            if (File.Exists(paths.SettingsFile))
            {
                return JsonSerializer.Deserialize<LauncherPreferences>(File.ReadAllText(paths.SettingsFile))
                       ?? new LauncherPreferences();
            }
        }
        catch
        {
            // Ignore corrupt settings and fall back to defaults.
        }

        return new LauncherPreferences();
    }

    public void Save(LauncherPreferences preferences)
    {
        Directory.CreateDirectory(paths.Root);
        File.WriteAllText(paths.SettingsFile, JsonSerializer.Serialize(preferences, JsonOptions));
    }

    public string LoadNick()
    {
        try
        {
            return File.Exists(paths.NickFile) ? File.ReadAllText(paths.NickFile).Trim() : "Player";
        }
        catch
        {
            return "Player";
        }
    }

    public void SaveNick(string nick)
    {
        try
        {
            Directory.CreateDirectory(paths.Root);
            File.WriteAllText(paths.NickFile, nick.Trim());
        }
        catch
        {
            // Best effort only.
        }
    }
}
