using System.Security.Cryptography;
using System.Text.Json;

namespace Aw.Sindri.Infrastructure.PhonePush;

/// <summary>
/// The owner's Apple key in Sindri's home: 'apns/key.p8' as downloaded from Apple, mode 600 or narrower, and 'apns/key.json' with
/// "keyId", "teamId" and "topic" (the app's bundle id). Read again for every send, so a changed or narrowed file counts at once.
/// </summary>
/// <param name="folder">The 'apns' folder.</param>
internal sealed class ApplePushKeys(string folder)
{
    internal const string KeyFile = "key.p8";

    internal const string SettingsFile = "key.json";

    private const UnixFileMode OwnerOnlyBits = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    internal string KeyPath => Path.Combine(folder, KeyFile);

    internal ApplePushKeyRead Read()
    {
        try
        {
            if (!File.Exists(KeyPath))
            {
                return new ApplePushKeyRead(Key: null);
            }

            if (!OperatingSystem.IsWindows() && (File.GetUnixFileMode(KeyPath) & ~OwnerOnlyBits) != 0)
            {
                return new ApplePushKeyRead(Key: null, "others can use the key file, so it isn't used", $"chmod 600 '{KeyPath}'");
            }

            return Load();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new ApplePushKeyRead(Key: null, "the key files can't be read", "check the owner and mode of " + folder);
        }
    }

    private ApplePushKeyRead Load()
    {
        var pem = File.ReadAllText(KeyPath);
        if (!Signs(pem))
        {
            return new ApplePushKeyRead(Key: null, KeyFile + " is not a P-256 private key", "download the key from Apple again and put it at " + KeyPath);
        }

        var settings = Path.Combine(folder, SettingsFile);
        var key = File.Exists(settings) ? Parse(File.ReadAllText(settings), pem) : null;
        return key is null
            ? new ApplePushKeyRead(Key: null, SettingsFile + " is missing or doesn't name keyId, teamId and topic", $"write {settings} as {{\"keyId\":\"...\",\"teamId\":\"...\",\"topic\":\"<the app's bundle id>\"}}")
            : new ApplePushKeyRead(key);
    }

    private static bool Signs(string pem)
    {
        try
        {
            using var key = ECDsa.Create();
            key.ImportFromPem(pem);
            _ = key.SignData([0], HashAlgorithmName.SHA256);
            return key.KeySize == 256;
        }
        catch (Exception e) when (e is ArgumentException or CryptographicException)
        {
            return false;
        }
    }

    private static ApplePushKey? Parse(string json, string pem)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            return Text(root, "keyId") is { } id && Text(root, "teamId") is { } team && Text(root, "topic") is { } topic
                ? new ApplePushKey(id, team, topic, pem)
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // why: these go into HTTP headers, so only printable ASCII without spaces is a value
    private static string? Text(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
        && value.GetString() is { Length: > 0 } text && text.All(static c => c is > ' ' and <= '~')
            ? text
            : null;
}
