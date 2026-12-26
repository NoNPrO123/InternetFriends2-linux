namespace Launcher.Core;

public sealed record ProgressInfo(string Status, int Percent);

public interface ILauncherSettings
{
    LauncherPreferences Load();
    void Save(LauncherPreferences preferences);
    string LoadNick();
    void SaveNick(string nick);
}

public interface IPackService
{
    Task<bool> EnsurePackCurrentAsync(Action<string> status, Action<int> progress, CancellationToken cancel = default);
    Task InstallPackAsync(string instance, Action<string> status, Action<int> progress, CancellationToken cancel = default);
    Task<string> ReadPackVersionAsync(CancellationToken cancel = default);
}

public interface IGameLauncher
{
    Task<bool> InstallAndLaunchAsync(string instance, string versionId, string username, string? javaPath,
        int memoryMb, bool launchAfterInstall, Action<string> status, Action<int> progress,
        CancellationToken cancel = default);
}
