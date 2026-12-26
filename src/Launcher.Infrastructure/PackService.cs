using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using CmlLib.Core;
using CmlLib.Core.Installers;
using CmlLib.Core.ModLoaders.FabricMC;
using Launcher.Core;

namespace Launcher.Infrastructure;

public sealed class PackService : IPackService
{
    private readonly LauncherPaths paths;

    public string? LastVersionName { get; private set; }

    public PackService(LauncherPaths paths)
    {
        this.paths = paths;
    }

    public async Task<bool> EnsurePackCurrentAsync(Action<string> status, Action<int> progress, CancellationToken cancel = default)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(20) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("InternetFriends2Launcher/1.0");
            using var json = JsonDocument.Parse(await http.GetStringAsync(LauncherPaths.ManifestUrl, cancel));
            var root = json.RootElement;
            var package = root.GetProperty("package").GetString()
                          ?? throw new InvalidDataException("В manifest не указано имя архива.");

            if (Path.GetFileName(package) != package || !package.EndsWith(".mrpack", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("В manifest указан некорректный архив.");

            var baseUri = new Uri(LauncherPaths.ManifestUrl);
            var packageUrl = new Uri(baseUri, package);
            var expectedHash = root.TryGetProperty("packageSha256", out var shaProp) ? shaProp.GetString() : null;

            if (File.Exists(paths.PackFile) && !string.IsNullOrWhiteSpace(expectedHash))
            {
                var currentHash = await HashUtil.GetSha256Async(paths.PackFile, cancel);
                if (currentHash.Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
                {
                    status("Обновлений нет. Подготавливаю запуск…");
                    return true;
                }

                if (root.TryGetProperty("delta", out var delta)
                    && currentHash.Equals(delta.GetProperty("source").GetString(), StringComparison.OrdinalIgnoreCase))
                {
                    var partial = paths.PackFile + ".partial";
                    try
                    {
                        var deltaFile = delta.GetProperty("file").GetString() ?? "";
                        if (!Regex.IsMatch(deltaFile, "^[a-zA-Z0-9._-]+[.]delta$"))
                            throw new InvalidDataException();

                        status("Загружаю только изменения сборки…");
                        var tail = await http.GetByteArrayAsync(new Uri(baseUri, deltaFile), cancel);
                        await UpdatePolicy.PatchAsync(paths.PackFile, partial, delta, tail, expectedHash, cancel);
                        File.Move(partial, paths.PackFile, overwrite: true);
                        return true;
                    }
                    catch (Exception)
                    {
                        if (File.Exists(partial))
                            File.Delete(partial);
                    }
                }

                status("Найдено обновление. Скачиваю сборку…");
            }
            else
            {
                status("Скачиваю сборку с сайта…");
            }

            Directory.CreateDirectory(paths.Root);
            var temp = paths.PackFile + ".download";
            using (var response = await http.GetAsync(packageUrl, HttpCompletionOption.ResponseHeadersRead, cancel))
            {
                response.EnsureSuccessStatusCode();
                var total = response.Content.Headers.ContentLength.GetValueOrDefault();
                await using var input = await response.Content.ReadAsStreamAsync(cancel);
                await using var output = File.Create(temp);
                var buffer = new byte[131072];
                long totalRead = 0;
                while (true)
                {
                    var read = await input.ReadAsync(buffer, cancel);
                    if (read <= 0)
                        break;
                    await output.WriteAsync(buffer.AsMemory(0, read), cancel);
                    totalRead += read;
                    if (total > 0)
                        progress((int)Math.Min(100, totalRead * 100 / total));
                }
            }

            if (!string.IsNullOrWhiteSpace(expectedHash))
            {
                var tempHash = await HashUtil.GetSha256Async(temp, cancel);
                if (!tempHash.Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
                {
                    File.Delete(temp);
                    throw new InvalidDataException("Контрольная сумма сборки не совпала. Архив удалён.");
                }
            }

            File.Move(temp, paths.PackFile, overwrite: true);
            return true;
        }
        catch (Exception ex)
        {
            if (File.Exists(paths.PackFile))
            {
                status("Сайт недоступен. Использую установленную сборку офлайн.");
                return true;
            }

            status("Сайт пока недоступен: " + ex.Message);
            return false;
        }
    }

    public async Task InstallPackAsync(string instance, Action<string> status, Action<int> progress, CancellationToken cancel = default)
    {
        Directory.CreateDirectory(instance);
        var launcher = new MinecraftLauncher(new MinecraftPath(instance));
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

        using var archive = ZipFile.OpenRead(paths.PackFile);
        var indexEntry = archive.GetEntry("modrinth.index.json")
                         ?? throw new InvalidDataException("В .mrpack нет modrinth.index.json.");
        await using var indexStream = indexEntry.Open();
        using var index = await JsonDocument.ParseAsync(indexStream, cancellationToken: cancel);
        var root = index.RootElement;
        var dependencies = root.GetProperty("dependencies");
        var gameVersion = dependencies.GetProperty("minecraft").GetString()
                          ?? throw new InvalidDataException("В сборке не указана версия Minecraft.");
        var loaderVersion = dependencies.GetProperty("fabric-loader").GetString()
                            ?? throw new InvalidDataException("В сборке не указан Fabric Loader.");
        var packId = root.TryGetProperty("versionId", out var vid) ? vid.GetString() ?? "unknown" : "unknown";
        var packName = root.TryGetProperty("name", out var nm) ? nm.GetString() ?? "Internet Friends 2" : "Internet Friends 2";
        LastVersionName = FabricInstaller.GetVersionName(gameVersion, loaderVersion);

        var markerValue = await HashUtil.GetSha256Async(paths.PackFile, cancel);
        var markerFile = paths.InstalledMarker(instance);
        var installed = File.Exists(markerFile)
                        && File.ReadAllText(markerFile).Trim().Equals(markerValue, StringComparison.OrdinalIgnoreCase);

        var files = root.GetProperty("files");
        var managedPaths = GetManagedPackPaths(instance, archive, files);

        if (!installed)
        {
            status($"Подготавливаю {packName} {packId}: Minecraft {gameVersion}…");
            await launcher.InstallAsync(gameVersion, fileProgress, byteProgress);
            status("Устанавливаю Fabric Loader " + loaderVersion + "…");
            await new FabricInstaller(new HttpClient()).Install(gameVersion, loaderVersion, new MinecraftPath(instance));
            status("Скачиваю моды и ресурсы сборки…");
            await InstallMrpackFilesAsync(instance, archive, files, status, progress, cancel);
            ApplyOverrides(instance, archive);
            PruneStaleManagedFiles(instance, managedPaths);
            SaveManagedPackPaths(instance, managedPaths);
            File.WriteAllText(markerFile, markerValue);
        }
        else
        {
            PruneStaleManagedFiles(instance, managedPaths);
            SaveManagedPackPaths(instance, managedPaths);
        }
    }

    public async Task<string> ReadPackVersionAsync(CancellationToken cancel = default)
    {
        using var archive = ZipFile.OpenRead(paths.PackFile);
        var entry = archive.GetEntry("modrinth.index.json")
                    ?? throw new InvalidDataException("В .mrpack нет modrinth.index.json.");
        await using var stream = entry.Open();
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancel);
        var deps = doc.RootElement.GetProperty("dependencies");
        var gameVersion = deps.GetProperty("minecraft").GetString()!;
        var loaderVersion = deps.GetProperty("fabric-loader").GetString()!;
        LastVersionName = FabricInstaller.GetVersionName(gameVersion, loaderVersion);
        return LastVersionName;
    }

    private async Task InstallMrpackFilesAsync(string instance, ZipArchive archive, JsonElement files,
        Action<string> status, Action<int> progress, CancellationToken cancel)
    {
        var fileList = files.EnumerateArray()
            .Where(f => !f.TryGetProperty("env", out var env)
                        || !env.TryGetProperty("client", out var client)
                        || client.GetString() != "unsupported")
            .ToArray();

        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        var done = 0;
        foreach (var file in fileList)
        {
            cancel.ThrowIfCancellationRequested();
            var relative = file.GetProperty("path").GetString()
                           ?? throw new InvalidDataException("В manifest есть путь без имени.");
            var target = SafeTarget(instance, relative);
            if (File.Exists(target) && !UpdatePolicy.Mod(relative))
            {
                done++;
                continue;
            }

            var hashes = file.GetProperty("hashes");
            string? algorithm = null;
            string? expected = null;
            if (hashes.TryGetProperty("sha1", out var sha1))
            {
                algorithm = "SHA1";
                expected = sha1.GetString();
            }
            else if (hashes.TryGetProperty("sha512", out var sha512))
            {
                algorithm = "SHA512";
                expected = sha512.GetString();
            }

            var valid = File.Exists(target) && !string.IsNullOrEmpty(expected)
                        && (await HashUtil.GetHashAsync(target, algorithm!, cancel)).Equals(expected, StringComparison.OrdinalIgnoreCase);
            if (valid)
            {
                done++;
                continue;
            }

            var urls = file.GetProperty("downloads").EnumerateArray()
                .Select(x => x.GetString())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Cast<string>()
                .ToArray();
            if (urls.Length == 0)
                throw new InvalidDataException("Для файла нет URL: " + relative);

            var dir = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            var temp = target + ".download";
            using (var response = await http.GetAsync(urls[0], HttpCompletionOption.ResponseHeadersRead, cancel))
            {
                response.EnsureSuccessStatusCode();
                await using var input = await response.Content.ReadAsStreamAsync(cancel);
                await using var output = File.Create(temp);
                await input.CopyToAsync(output, cancel);
            }

            if (!string.IsNullOrEmpty(expected)
                && !(await HashUtil.GetHashAsync(temp, algorithm!, cancel)).Equals(expected, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(temp);
                throw new InvalidDataException("Не совпала контрольная сумма файла " + relative);
            }

            File.Move(temp, target, overwrite: true);
            done++;
            status($"Сборка: файлы {done}/{fileList.Length}");
            progress((int)((double)done * 100 / Math.Max(1, fileList.Length)));
        }
    }

    private static void ApplyOverrides(string instance, ZipArchive archive)
    {
        foreach (var entry in archive.Entries.Where(e =>
                     e.FullName.StartsWith("overrides/", StringComparison.OrdinalIgnoreCase)
                     && !e.FullName.EndsWith("/", StringComparison.Ordinal)))
        {
            var relative = entry.FullName.Substring("overrides/".Length);
            var target = SafeTarget(instance, relative);
            UpdatePolicy.Apply(relative, target, entry);
        }
    }

    private static HashSet<string> GetManagedPackPaths(string instance, ZipArchive archive, JsonElement files)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in files.EnumerateArray())
        {
            if (item.TryGetProperty("env", out var env)
                && env.TryGetProperty("client", out var client)
                && client.GetString() == "unsupported")
                continue;

            var relative = item.GetProperty("path").GetString()
                           ?? throw new InvalidDataException("В manifest есть путь без имени.");
            SafeTarget(instance, relative);
            set.Add(relative.Replace('\\', '/'));
        }

        foreach (var entry in archive.Entries.Where(e =>
                     e.FullName.StartsWith("overrides/", StringComparison.OrdinalIgnoreCase)
                     && !e.FullName.EndsWith("/", StringComparison.Ordinal)))
        {
            var relative = entry.FullName.Substring("overrides/".Length);
            SafeTarget(instance, relative);
            set.Add(relative.Replace('\\', '/'));
        }

        return set;
    }

    private static void PruneStaleManagedFiles(string instance, HashSet<string> currentPaths)
    {
        var oldPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var marker = Path.Combine(instance, ".if2-managed-files.json");
        if (File.Exists(marker))
        {
            try
            {
                var list = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(marker));
                if (list != null)
                    oldPaths.UnionWith(list);
            }
            catch
            {
                // Ignore bad marker.
            }
        }

        foreach (var path in oldPaths.Except(currentPaths, StringComparer.OrdinalIgnoreCase))
        {
            if (!UpdatePolicy.Mod(path) || path.Contains(".."))
                continue;

            var full = SafeTarget(instance, path);
            if (File.Exists(full))
                File.Delete(full);
        }
    }

    private static void SaveManagedPackPaths(string instance, HashSet<string> paths)
    {
        Directory.CreateDirectory(instance);
        var marker = Path.Combine(instance, ".if2-managed-files.json");
        var temp = marker + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(paths.OrderBy(x => x, StringComparer.OrdinalIgnoreCase)));
        File.Move(temp, marker, overwrite: true);
    }

    public static string SafeTarget(string root, string relative)
    {
        var rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var normalized = relative.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
        var fullPath = Path.GetFullPath(Path.Combine(root, normalized));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!fullPath.StartsWith(rootFull, comparison))
            throw new InvalidDataException("В архиве обнаружен недопустимый путь.");
        return fullPath;
    }
}
