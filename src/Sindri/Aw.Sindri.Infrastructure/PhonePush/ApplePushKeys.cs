using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace Aw.Sindri.Infrastructure.PhonePush;

/// <summary>
/// The owner's Apple key in Sindri's home: 'apns/key.p8' as downloaded from Apple, mode 600 or narrower, and 'apns/key.json' with
/// "keyId", "teamId" and "topic" (the app's bundle id). Read again for every send, so a changed or narrowed file counts at once.
/// The key file is opened once: its mode is read from the open file, and so is its text. A link is refused.
/// </summary>
/// <param name="folder">The 'apns' folder.</param>
/// <param name="open">Opens the key file; a test changes the path while the file is open.</param>
internal sealed class ApplePushKeys(string folder, Func<string, SafeFileHandle>? open = null)
{
    internal const string KeyFile = "key.p8";

    internal const string SettingsFile = "key.json";

    private const UnixFileMode OwnerOnlyBits = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    internal string KeyPath => Path.Combine(folder, KeyFile);

    internal ApplePushKeyRead Read()
    {
        try
        {
            if (new FileInfo(KeyPath).LinkTarget is not null)
            {
                return new ApplePushKeyRead(Key: null, "the key file is a link, so it isn't used", "put the file itself at " + KeyPath);
            }

            if (!File.Exists(KeyPath))
            {
                return new ApplePushKeyRead(Key: null);
            }

            using var handle = (open ?? Open)(KeyPath);
            if (!OperatingSystem.IsWindows() && (File.GetUnixFileMode(handle) & ~OwnerOnlyBits) != 0)
            {
                return new ApplePushKeyRead(Key: null, "others can use the key file, so it isn't used", $"chmod 600 '{KeyPath}'");
            }

            return Load(Text(handle));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new ApplePushKeyRead(Key: null, "the key files can't be read", "check the owner and mode of " + folder);
        }
    }

    private static SafeFileHandle Open(string path) => File.OpenHandle(path);

    private static string Text(SafeFileHandle handle)
    {
        using var stream = new FileStream(handle, FileAccess.Read);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private ApplePushKeyRead Load(string pem)
    {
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
            return Member(root, "keyId") is { } id && Member(root, "teamId") is { } team && Member(root, "topic") is { } topic
                ? new ApplePushKey(id, team, topic, pem)
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // why: these go into HTTP headers, so only printable ASCII without spaces is a value
    private static string? Member(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
        && value.GetString() is { Length: > 0 } text && text.All(static c => c is > ' ' and <= '~')
            ? text
            : null;
}
