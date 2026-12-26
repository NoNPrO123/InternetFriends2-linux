using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Launcher.Core;

namespace Launcher.Infrastructure;

public static class UpdatePolicy
{
    public static bool Mod(string path)
    {
        var normalized = path.Replace('\\', '/');
        return normalized.StartsWith("mods/", StringComparison.OrdinalIgnoreCase)
               && normalized.EndsWith(".jar", StringComparison.OrdinalIgnoreCase);
    }

    public static void Apply(string path, string target, ZipArchiveEntry entry)
    {
        var exists = File.Exists(target);
        var normalizeSmoothScroll = path.Equals("config/smoothscroll.json", StringComparison.OrdinalIgnoreCase);

        if (exists && !Mod(path) && !normalizeSmoothScroll)
            return;

        var dir = Path.GetDirectoryName(target);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            if (exists && normalizeSmoothScroll)
            {
                JsonObject? json;
                try
                {
                    json = JsonNode.Parse(File.ReadAllText(target), null, new JsonDocumentOptions
                    {
                        AllowTrailingCommas = true,
                        CommentHandling = JsonCommentHandling.Skip
                    }) as JsonObject;
                }
                catch (JsonException)
                {
                    return;
                }

                if (json?["Chat"] is not JsonObject chat
                    || chat["Smoothness"] is not JsonValue smoothness
                    || !smoothness.TryGetValue<double>(out var smoothValue)
                    || smoothValue != 0.0
                    || chat["Opening Speed"] is not JsonValue opening
                    || !opening.TryGetValue<double>(out var openingValue)
                    || openingValue == 0.0)
                {
                    return;
                }

                chat["Opening Speed"] = 0.0;
                File.WriteAllText(temp, json.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));

                var backup = target + ".before-if2-112";
                if (!File.Exists(backup))
                    File.Copy(target, backup);
            }
            else
            {
                if (exists && new FileInfo(target).Length == entry.Length)
                {
                    using var current = File.OpenRead(target);
                    using var incoming = entry.Open();
                    if (SHA256.HashData(current).SequenceEqual(SHA256.HashData(incoming)))
                        return;
                }

                using var input = entry.Open();
                using var output = File.Create(temp);
                input.CopyTo(output);
            }

            File.Move(temp, target, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }

    public static async Task PatchAsync(string source, string output, JsonElement spec, byte[] tail, string expected, CancellationToken cancel = default)
    {
        var tailHash = Convert.ToHexString(SHA256.HashData(tail));
        if (!tailHash.Equals(spec.GetProperty("sha256").GetString(), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Ошибка проверки патча");

        await using var oldFile = File.OpenRead(source);
        await using var destination = File.Create(output);
        var buffer = new byte[131072];
        var last = 0L;

        foreach (var item in spec.GetProperty("ranges").EnumerateArray())
        {
            var offset = item[0].GetInt64();
            var length = item[1].GetInt64();
            if (offset < last || length < 0 || offset > oldFile.Length - length)
                throw new InvalidDataException();

            oldFile.Position = offset;
            last = offset + length;
            while (length > 0)
            {
                var n = await oldFile.ReadAsync(buffer.AsMemory(0, (int)Math.Min(length, buffer.Length)), cancel);
                if (n == 0)
                    throw new EndOfStreamException();
                await destination.WriteAsync(buffer.AsMemory(0, n), cancel);
                length -= n;
            }
        }

        await destination.WriteAsync(tail, cancel);
        destination.Position = 0;
        var hash = Convert.ToHexString(await SHA256.HashDataAsync(destination, cancel));
        if (!hash.Equals(expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Ошибка проверки сборки");
    }
}
