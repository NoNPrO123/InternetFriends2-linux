namespace Launcher.Core;

public sealed class LauncherPreferences
{
    public bool LaunchAfterInstall { get; set; } = true;

    public bool HideLauncherOnGameStart { get; set; }

    public string GameDirectory { get; set; } = "";

    public int JavaVersion { get; set; } = 21;

    public string JavaPath { get; set; } = "";

    public int MemoryMb { get; set; } = 6144;

    public string AuthMode { get; set; } = "online";

    public LauncherPreferences Copy() => new()
    {
        LaunchAfterInstall = LaunchAfterInstall,
        HideLauncherOnGameStart = HideLauncherOnGameStart,
        GameDirectory = GameDirectory,
        JavaVersion = JavaVersion,
        JavaPath = JavaPath,
        MemoryMb = MemoryMb,
        AuthMode = AuthMode
    };
}
