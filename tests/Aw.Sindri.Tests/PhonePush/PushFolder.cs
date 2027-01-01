using System.Security.Cryptography;
using Aw.Sindri.Infrastructure.PhonePush;

namespace Aw.Sindri.Tests.PhonePush;

/// <summary>A temp folder like the one in Sindri's home, with a key made here, never one of Apple's.</summary>
internal sealed class PushFolder : IDisposable
{
    private const string Settings = """{"keyId":"KEY1234567","teamId":"TEAM123456","topic":"com.example.sindri"}""";

    private readonly string _home = Directory.CreateTempSubdirectory("aw-push-").FullName;

    public PushFolder(bool withKey = true)
    {
        _ = Directory.CreateDirectory(Folder);
        if (withKey)
        {
            using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            PublicPart = key.ExportSubjectPublicKeyInfo();
            Write(ApplePushKeys.KeyFile, key.ExportPkcs8PrivateKeyPem());
            Write(ApplePushKeys.SettingsFile, Settings);
        }
    }

    public string Folder => Path.Combine(_home, "apns");

    public byte[] PublicPart { get; } = [];

    public ApplePushKeys Keys => new(Folder);

    public ApplePushRefusal Refusal => new(Folder);

    public void Write(string name, string text)
    {
        File.WriteAllText(Path.Combine(Folder, name), text);
        Mode(name, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    public void Mode(string name, UnixFileMode mode)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(Path.Combine(Folder, name), mode);
        }
    }

    public void Dispose() => Directory.Delete(_home, recursive: true);
}
