using System.Runtime.InteropServices;

namespace Launcher.Core;

public sealed class LauncherPaths
{
    public const string ManifestUrl = "https://internet-friends.ru/downloads/manifest-v2.json";

    public string Root { get; }

    public string DefaultInstance => Path.Combine(Root, "game");

    public string PackFile => Path.Combine(Root, "if2-current.mrpack");

    public string NickFile => Path.Combine(Root, "nickname.txt");

    public string SettingsFile => Path.Combine(Root, "settings.json");

    public string AccountsFile => Path.Combine(Root, "cml_accounts.json");

    public string LaunchLog => Path.Combine(Root, "game-launch.log");

    public string InstalledMarker(string instance) =>
        string.Equals(instance, DefaultInstance, StringComparison.OrdinalIgnoreCase)
            ? Path.Combine(Root, "installed-pack.txt")
            : Path.Combine(instance, ".if2-installed-pack.txt");

    public string ManagedFilesMarker(string instance) => Path.Combine(instance, ".if2-managed-files.json");

    public LauncherPaths()
        : this(Path.Combine(GetLocalAppData(), "InternetFriends2"))
    {
    }

    public LauncherPaths(string root)
    {
        Root = root;
    }

    public static string GetLocalAppData()
    {
        var xdg = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        if (!string.IsNullOrWhiteSpace(xdg))
            return xdg;

        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(local))
            return local;

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(home, ".local", "share");
    }

    public string GetInstance(LauncherPreferences preferences) =>
        string.IsNullOrWhiteSpace(preferences.GameDirectory)
            ? DefaultInstance
            : preferences.GameDirectory;

    public static string GetJavaExecutableName() => RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "java.exe" : "java";
}
