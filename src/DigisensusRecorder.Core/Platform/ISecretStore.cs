namespace DigisensusRecorder.Core;

public interface ISecretStore
{
    string? Get(string key);

    void Set(string key, string value);

    void Delete(string key);
}

public static class SecretStoreExtensions
{
    public static void SetOrDelete(this ISecretStore secrets, string key, string? value)
    {
        if (string.IsNullOrEmpty(value)) secrets.Delete(key);
        else secrets.Set(key, value);
    }
}
