using System.Security.Cryptography;
using System.Text.Json;
using Aw.Kernel.Data;
using Microsoft.Win32.SafeHandles;

namespace Aw.Sindri.Infrastructure.PhonePush;

/// <summary>
/// The owner's Apple key in Sindri's home: 'apns/key.p8' as downloaded from Apple, mode 600, and 'apns/key.json' with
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

    internal string KeyPath { get; } = Path.Combine(folder, KeyFile);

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
                return Missing();
            }

            using var handle = (open ?? Open)(KeyPath);
            if (!OperatingSystem.IsWindows() && FileModes.TryRead(handle) != OwnerOnlyBits)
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

    // why: a folder with something in it was meant to send, and "off" would not say what is left to do
    private ApplePushKeyRead Missing() =>
        Directory.Exists(folder) && (File.Exists(Path.Combine(folder, SettingsFile)) || Directory.EnumerateFiles(folder, "*.p8").Any())
            ? new ApplePushKeyRead(Key: null, KeyFile + " is missing", "give the key file that Apple let you download the name " + KeyPath)
            : new ApplePushKeyRead(Key: null);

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
        if (key is not null && !(AppleId(key.KeyId) && AppleId(key.TeamId)))
        {
            return new ApplePushKeyRead(Key: null, "keyId and teamId in " + SettingsFile + " must each be 10 capital letters or digits",
                "copy the Key ID and the Team ID from the Apple developer account into " + settings);
        }

        return key is null
            ? new ApplePushKeyRead(Key: null, SettingsFile + " is missing or doesn't name keyId, teamId and topic",
                $"write {settings} as {{\"keyId\":\"...\",\"teamId\":\"...\",\"topic\":\"<the app's bundle id>\"}}")
            : new ApplePushKeyRead(key);
    }

    private static bool AppleId(string id) => id.Length == 10 && id.All(static c => char.IsAsciiDigit(c) || char.IsAsciiLetterUpper(c));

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
                && topic.All(static c => c is > ' ' and <= '~')
                ? new ApplePushKey(id, team, topic, pem)
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // The topic goes straight into a header. AppleId checks both IDs separately so doctor can explain an invalid ID.
    private static string? Member(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
        && value.GetString() is { Length: > 0 } text
            ? text
            : null;
}
