using System.Security.Cryptography;

namespace Launcher.Core;

public static class HashUtil
{
    public static async Task<string> GetHashAsync(string file, string algorithm, CancellationToken cancel = default)
    {
        using HashAlgorithm hash = algorithm.ToUpperInvariant() switch
        {
            "SHA1" => SHA1.Create(),
            "SHA512" => SHA512.Create(),
            _ => SHA256.Create()
        };
        await using var stream = File.OpenRead(file);
        return Convert.ToHexString(await hash.ComputeHashAsync(stream, cancel)).ToLowerInvariant();
    }

    public static Task<string> GetSha256Async(string file, CancellationToken cancel = default) =>
        GetHashAsync(file, "SHA256", cancel);
}
