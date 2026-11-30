using System.Security.Cryptography;
using System.Text.Json;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public sealed class ProtectedSecretStore(string path) : ISecretStore
{
    private const int ReadAttempts = 3;
    private static readonly TimeSpan BetweenAttempts = TimeSpan.FromMilliseconds(40);

    private readonly Lock gate = new();
    private Dictionary<string, string>? secrets;

    public string? Get(string key)
    {
        lock (gate) return (secrets ??= Read())?.GetValueOrDefault(key);
    }

    public void Set(string key, string value)
    {
        lock (gate)
        {
            Stored()[key] = value;
            Save();
        }
    }

    public void Delete(string key)
    {
        lock (gate)
        {
            if (Stored().Remove(key)) Save();
        }
    }

    private Dictionary<string, string> Stored() =>
        secrets ??= Read() ?? throw new IOException($"{Path.GetFileName(path)} could not be read, so it was left as it is.");

    private Dictionary<string, string>? Read()
    {
        for (var attempt = 1; attempt <= ReadAttempts; attempt++)
        {
            try
            {
                if (!File.Exists(path)) return [];
                var plain = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
                return JsonSerializer.Deserialize<Dictionary<string, string>>(plain) ?? [];
            }
            catch (Exception error) when (error is CryptographicException or JsonException)
            {
                return [];
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                if (attempt < ReadAttempts) Thread.Sleep(BetweenAttempts);
            }
        }
        return null;
    }

    private void Save()
    {
        var folder = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
        var sealedBytes = ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(secrets), null, DataProtectionScope.CurrentUser);
        var partial = path + ".part";
        File.WriteAllBytes(partial, sealedBytes);
        File.Move(partial, path, overwrite: true);
    }
}
