using System.Security.Cryptography;
using System.Text;

namespace DigisensusRecorder.Core;

public sealed class AppVersion
{
    private readonly Lazy<string?> deviceID;

    public AppVersion(IAppInfo app, IHardwareIdentity hardware)
    {
        Version = app.Version;
        Build = app.Build;
        Distribution = app.Distribution;
        deviceID = new Lazy<string?>(() => hardware.HardwareId is { Length: > 0 } id ? DeviceIdentifier(id) : null);
    }

    public string Version { get; }

    public string Build { get; }

    public string Distribution { get; }

    public string? DeviceID => deviceID.Value;

    public event Action? UpdateRequired;

    public static string DeviceIdentifier(string hardwareId) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"digisensus-recorder-device:{hardwareId}")));

    public void Tag(HttpRequestMessage request, bool withDevice = true)
    {
        request.SetHeader("X-App-Build", Build);
        request.SetHeader("X-App-Distribution", Distribution);
        if (withDevice && DeviceID is { } id) request.SetHeader("X-Device-ID", id);
    }

    public void NoteRefusal(int status)
    {
        if (status == 426) UpdateRequired?.Invoke();
    }
}
