using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Launcher.Core;
using Launcher.Infrastructure;

var failures = new List<string>();

void Check(bool condition, string name)
{
    if (!condition)
        failures.Add(name);
    Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
}

// SafeTarget prevents path traversal.
var tempRoot = Path.Combine(Path.GetTempPath(), "if2-tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(tempRoot);
try
{
    var safe = PackService.SafeTarget(tempRoot, "mods/example.jar");
    Check(safe.StartsWith(Path.GetFullPath(tempRoot), StringComparison.Ordinal), "SafeTarget allows valid path");
    var blocked = false;
    try
    {
        PackService.SafeTarget(tempRoot, "../../etc/passwd");
    }
    catch (InvalidDataException)
    {
        blocked = true;
    }
    Check(blocked, "SafeTarget blocks path traversal");

    // UpdatePolicy.Mod only treats mods/*.jar as managed mod files.
    Check(UpdatePolicy.Mod("mods/foo.jar"), "UpdatePolicy.Mod accepts mods jar");
    Check(!UpdatePolicy.Mod("config/foo.json"), "UpdatePolicy.Mod rejects config");

    // UpdatePolicy.Apply preserves existing non-mod files.
    var archivePath = Path.Combine(tempRoot, "test.zip");
    using (var archive = ZipFile.Open(archivePath, ZipArchiveMode.Create))
    {
        var entry = archive.CreateEntry("overrides/config/keep.txt");
        await using var writer = new StreamWriter(entry.Open());
        await writer.WriteAsync("new");
    }

    using (var archive = ZipFile.OpenRead(archivePath))
    {
        var entry = archive.GetEntry("overrides/config/keep.txt")!;
        var target = Path.Combine(tempRoot, "config", "keep.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.WriteAllText(target, "old");
        UpdatePolicy.Apply("config/keep.txt", target, entry);
        Check(File.ReadAllText(target) == "old", "UpdatePolicy preserves existing config override");

        var modTarget = Path.Combine(tempRoot, "mods", "foo.jar");
        Directory.CreateDirectory(Path.GetDirectoryName(modTarget)!);
        File.WriteAllText(modTarget, "old");
        UpdatePolicy.Apply("mods/foo.jar", modTarget, entry);
        Check(File.ReadAllText(modTarget) == "new", "UpdatePolicy updates existing mod override");
    }

    // HashUtil works on SHA1/SHA256/SHA512.
    var hashFile = Path.Combine(tempRoot, "hash.txt");
    File.WriteAllText(hashFile, "hello");
    var sha256 = await HashUtil.GetSha256Async(hashFile);
    var expected = Convert.ToHexString(SHA256.HashData("hello"u8)).ToLowerInvariant();
    Check(sha256 == expected, "HashUtil SHA256 matches");
    var sha1 = await HashUtil.GetHashAsync(hashFile, "SHA1");
    Check(sha1.Length == 40, "HashUtil SHA1 length");

    // UpdatePolicy.Patch reconstructs a file from ranges + tail.
    var sourceFile = Path.Combine(tempRoot, "source.bin");
    var outputFile = Path.Combine(tempRoot, "output.bin");
    var source = "ABCDEFGHIJ"u8.ToArray();
    File.WriteAllBytes(sourceFile, source);
    var tail = "XYZ"u8.ToArray();
    var expectedBytes = new byte[] { (byte)'A', (byte)'B', (byte)'C', (byte)'X', (byte)'Y', (byte)'Z' };
    var expectedHash = Convert.ToHexString(SHA256.HashData(expectedBytes)).ToLowerInvariant();
    var tailHash = Convert.ToHexString(SHA256.HashData(tail)).ToLowerInvariant();
    var specJson = JsonSerializer.SerializeToElement(new
    {
        sha256 = tailHash,
        ranges = new[] { new long[] { 0, 3 } }
    });
    await UpdatePolicy.PatchAsync(sourceFile, outputFile, specJson, tail, expectedHash);
    Check(File.ReadAllBytes(outputFile).SequenceEqual(expectedBytes), "UpdatePolicy.Patch reconstructs file");
}
finally
{
    try { Directory.Delete(tempRoot, recursive: true); } catch { }
}

if (failures.Count > 0)
{
    Console.Error.WriteLine($"{failures.Count} test(s) failed: {string.Join(", ", failures)}");
    return 1;
}

Console.WriteLine("All tests passed.");
return 0;
