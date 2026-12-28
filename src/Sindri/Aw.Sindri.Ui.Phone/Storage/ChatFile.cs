using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Aw.Kernel.Json;
using Aw.Sindri.Ui.Phone.Chat;

namespace Aw.Sindri.Ui.Phone.Storage;

/// <summary>One chat's unsent text, in a file of its own.</summary>
/// <param name="folder">The folder of all of them.</param>
/// <param name="chat">What names this chat: the computer, the agent and the session.</param>
[SuppressMessage("Design", "MA0182", Justification = "The way to a session page, card 11 of issue 7040, makes one.")]
internal sealed class ChatFile(string folder, string chat) : IChatMemory
{
    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(StorageJsonContext.Default);

    private readonly string _path = Path.Combine(folder, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(chat))) + ".json");

    private byte[]? _written;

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

            _ = Directory.CreateDirectory(folder);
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
