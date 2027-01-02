using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Aw.Kernel.Json;
using Aw.Sindri.Ui.Phone.Chat;

namespace Aw.Sindri.Ui.Phone.Storage;

/// <summary>One chat's unsent text, in a file of its own in its computer's folder.</summary>
internal sealed class ChatFile : IChatMemory
{
    private static readonly TimeSpan _keptFor = TimeSpan.FromDays(30);
    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(StorageJsonContext.Default);

    private readonly string _folder;
    private readonly string _path;

    private byte[]? _written;

    /// <summary>The file of one chat. Files that nothing wrote for 30 days go now.</summary>
    /// <param name="root">The folder of all of them.</param>
    /// <param name="computer">The computer's id.</param>
    /// <param name="chat">What names the chat there: the agent and the session.</param>
    /// <param name="clock">Knows the time.</param>
    internal ChatFile(string root, string computer, string chat, TimeProvider clock)
    {
        _folder = FolderOf(root, computer);
        _path = Path.Combine(_folder, Hash(chat) + ".json");
        DropOld(root, clock.GetUtcNow() - _keptFor);
    }

    /// <summary>Removes what one computer's chats kept.</summary>
    /// <param name="root">The folder of all of them, or null on a phone that keeps none.</param>
    /// <param name="computer">The computer's id.</param>
    internal static void Forget(string? root, string computer)
    {
        if (root is null)
        {
            return;
        }

        try
        {
            var folder = FolderOf(root, computer);
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
        {
            // why: the computer is removed either way, and its files go after 30 days
        }
    }

    /// <summary>Where one computer's files are.</summary>
    /// <param name="root">The folder of all of them.</param>
    /// <param name="computer">The computer's id.</param>
    /// <returns>Its folder.</returns>
    internal static string FolderOf(string root, string computer) => Path.Combine(root, Hash(computer));

    private static string Hash(string name) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(name)));

    private static void DropOld(string root, DateTimeOffset before)
    {
        try
        {
            if (!Directory.Exists(root))
            {
                return;
            }

            foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Where(f => File.GetLastWriteTimeUtc(f) < before.UtcDateTime))
            {
                File.Delete(file);
            }
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
        {
            // why: an old file that stays is read by nobody, and the next page tries again
        }
    }

    /// <inheritdoc />
    public KeptChat? Load()
    {
        try
        {
            return File.Exists(_path)
                ? AwJson.Deserialize<KeptChat>(File.ReadAllBytes(_path), _json).Match(static kept => (KeptChat?)kept, static _ => null)
                : null;
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
        {
            // why: a draft that can't be read must not keep the page from opening
            return null;
        }
    }

    /// <inheritdoc />
    public void Save(KeptChat chat)
    {
        try
        {
            if (chat.Draft.Length == 0 && chat.Messages.Count == 0)
            {
                _written = null;
                if (File.Exists(_path))
                {
                    File.Delete(_path);
                }

                return;
            }

            var bytes = AwJson.Serialize(chat, _json);
            // why: every poll saves, and nearly always the same
            if (_written is { } last && last.AsSpan().SequenceEqual(bytes))
            {
                return;
            }

            _ = Directory.CreateDirectory(_folder);
            var next = _path + ".new";
            File.WriteAllBytes(next, bytes);
            File.Move(next, _path, overwrite: true);
            _written = bytes;
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
        {
            // why: the text is still on the screen; the next change writes it again
            _written = null;
        }
    }
}
