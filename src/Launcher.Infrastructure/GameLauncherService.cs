using System.Diagnostics;
using System.Text.Json;
using CmlLib.Core;
using CmlLib.Core.Auth;
using CmlLib.Core.Installers;
using CmlLib.Core.ProcessBuilder;
using CmlLib.Core.VersionLoader;
using Launcher.Core;

namespace Launcher.Infrastructure;

public sealed class GameLauncherService
{
    private readonly LauncherPaths paths;
    private readonly object logLock = new();

    public GameLauncherService(LauncherPaths paths)
    {
        this.paths = paths;
    }

    public async Task<Process> LaunchAsync(string instance, string versionName, MSession session,
        string? javaPath, int memoryMb, Action<string> status, Action<int> progress,
        CancellationToken cancel = default)
    {
        var mcPath = new MinecraftPath(instance);
        var launcher = new MinecraftLauncher(mcPath);

        var missing = GetMissingFabricLibraries(mcPath, versionName);
        if (missing.Count > 0)
        {
            status("Дозагружаю компоненты Fabric…");
            var fileProgress = new Progress<InstallerProgressChangedEventArgs>(p =>
            {
                status($"{p.Name}  ·  {p.ProgressedTasks}/{p.TotalTasks}");
                if (p.TotalTasks > 0)
                    progress((int)((double)p.ProgressedTasks * 100 / p.TotalTasks));
            });
            var byteProgress = new Progress<ByteProgress>(p =>
            {
                if (p.TotalBytes > 0)
                    progress((int)((double)p.ProgressedBytes * 100 / p.TotalBytes));
            });
            await launcher.GetAllVersionsAsync();
            await launcher.InstallAsync(versionName, fileProgress, byteProgress);
            missing = GetMissingFabricLibraries(mcPath, versionName);
            if (missing.Count > 0)
                throw new InvalidDataException("Не удалось загрузить библиотеку Fabric: " + missing[0]);
        }

        var maxMemory = Math.Max(512, (int)Math.Min(2147483647L,
            GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1024 / 1024));
        var memory = Math.Clamp(memoryMb, 512, maxMemory);

        var parameters = MinecraftLauncherParameters.CreateDefault(mcPath);
        parameters.VersionLoader = new LocalJsonVersionLoader(mcPath);
        var process = await new MinecraftLauncher(parameters).BuildProcessAsync(versionName, new MLaunchOption
        {
            Session = session,
            MaximumRamMb = memory,
            MinimumRamMb = Math.Min(1024, memory),
            JavaPath = string.IsNullOrWhiteSpace(javaPath) ? null : javaPath
        });

        Directory.CreateDirectory(paths.Root);
        File.AppendAllText(paths.LaunchLog,
            $"\r\n[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] Launch requested: {session.Username}; version={versionName}; java={process.StartInfo.FileName}\r\n");

        ApplyGpuEnvironment(process.StartInfo);

        process.StartInfo.UseShellExecute = false;
        process.StartInfo.CreateNoWindow = true;
        process.StartInfo.RedirectStandardOutput = true;
        process.StartInfo.RedirectStandardError = true;
        process.EnableRaisingEvents = true;
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data != null)
                AppendGameLog(e.Data);
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data != null)
                AppendGameLog(e.Data);
        };

        status("Запускаю игру: " + session.Username + "…");
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        await Task.Delay(1200, cancel);
        return process;
    }

    private static void ApplyGpuEnvironment(ProcessStartInfo startInfo)
    {
        if (!OperatingSystem.IsLinux())
            return;

        // Force the discrete GPU on hybrid laptops. Environment variables are only
        // set when the user hasn't already configured them explicitly.
        var hasNvidia = File.Exists("/proc/driver/nvidia/version")
                        || Directory.Exists("/proc/driver/nvidia")
                        || File.Exists("/dev/nvidia0");

        SetIfMissing(startInfo, "DRI_PRIME", "1");
        if (hasNvidia)
        {
            SetIfMissing(startInfo, "__NV_PRIME_RENDER_OFFLOAD", "1");
            SetIfMissing(startInfo, "__GLX_VENDOR_LIBRARY_NAME", "nvidia");
            SetIfMissing(startInfo, "__VK_LAYER_NV_optimus", "NVIDIA_only");
        }
    }

    private static void SetIfMissing(ProcessStartInfo startInfo, string name, string value)
    {
        if (!startInfo.Environment.ContainsKey(name) || string.IsNullOrEmpty(startInfo.Environment[name]))
            startInfo.Environment[name] = value;
    }

    private void AppendGameLog(string line)
    {
        lock (logLock)
        {
            try
            {
                File.AppendAllText(paths.LaunchLog, line + Environment.NewLine);
            }
            catch
            {
                // Logging must never crash the launcher.
            }
        }
    }

    private static List<string> GetMissingFabricLibraries(MinecraftPath mcPath, string versionName)
    {
        var versionJson = mcPath.GetVersionJsonPath(versionName);
        if (!File.Exists(versionJson))
            return ["не найден профиль " + versionName];

        using var doc = JsonDocument.Parse(File.ReadAllText(versionJson));
        var list = new List<string>();
        foreach (var item in doc.RootElement.GetProperty("libraries").EnumerateArray())
        {
            if (!item.TryGetProperty("name", out var nameProp))
                continue;

            var parts = nameProp.GetString()?.Split(':');
            if (parts == null || parts.Length < 3)
                continue;

            var group = parts[0].Replace('.', Path.DirectorySeparatorChar);
            var artifact = parts[1];
            var version = parts[2];
            var classifier = parts.Length > 3 ? "-" + parts[3] : "";
            var jar = artifact + "-" + version + classifier + ".jar";
            var fullPath = Path.Combine(mcPath.Library, group, artifact, version, jar);
            if (!File.Exists(fullPath))
                list.Add($"{parts[0]}:{artifact}:{version}");
        }

        return list;
    }
}
