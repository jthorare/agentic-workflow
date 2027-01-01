using System.Text;
using System.Text.RegularExpressions;
using Aw.Kernel;
using Aw.Redaction;
using Aw.Transcripts.Core;
using Aw.Transcripts.Infrastructure.Files;

namespace Aw.Transcripts.Infrastructure.Reading;

/// <summary>
/// Streams one transcript file line by line through its provider's <see cref="ILineReader"/> (files can be over 100 MB,
/// so a file is never read into one string). Turn text goes through the secret scrubber before it is kept. A transcript
/// is untrusted data: it is parsed, never followed.
/// </summary>
/// <param name="redactor">The secret scrubber.</param>
internal sealed class TranscriptFileReader(IRedactor redactor)
{
    public async ValueTask<Result<ParsedFile>> Read(TranscriptFile file, CancellationToken cancellationToken, bool withTurns = true, long tailBytes = 0)
    {
        if (file.Provider == TranscriptProvider.Antigravity)
        {
            return AntigravityReader.Read(file, Scrub, withTurns, cancellationToken);
        }

        return await Lines(file, tailBytes, static (_, _) => false, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads from the start until the file has said where and when its conversation began, or until <paramref name="most"/> characters.</summary>
    internal async ValueTask<Result<ParsedFile>> ReadStart(TranscriptFile file, long most, CancellationToken cancellationToken) =>
        await Lines(file, tailBytes: 0, (parsed, read) => (parsed.Cwd is not null && parsed.First is not null) || read >= most, cancellationToken).ConfigureAwait(false);

    private async ValueTask<Result<ParsedFile>> Lines(TranscriptFile file, long tailBytes, Func<ParsedFile, long, bool> isEnough, CancellationToken cancellationToken)
    {
        var parsed = new ParsedFile();
        var reader = LineReader(file);
        try
        {
            var stream = new FileStream(file.Path, new FileStreamOptions { Mode = FileMode.Open, Access = FileAccess.Read, Share = FileShare.ReadWrite | FileShare.Delete, Options = FileOptions.SequentialScan | FileOptions.Asynchronous });
            await using (stream.ConfigureAwait(false))
            {
                parsed.IsTail = tailBytes > 0 && stream.Length > tailBytes;
                using var text = await Open(stream, parsed.IsTail ? tailBytes : 0, cancellationToken).ConfigureAwait(false);
                var (number, read) = (0, 0L);
                while (!isEnough(parsed, read) && await text.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
                {
                    number++;
                    read += line.Length;
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        ReadLine(reader, number, line, parsed);
                    }
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return TranscriptsErrors.Unreadable.With($"{file.SessionOf().Value}: {exception.GetType().Name}");
        }

        return parsed;
    }

    // why: a tail starts inside a line, which is dropped
    private static async ValueTask<StreamReader> Open(FileStream stream, long tailBytes, CancellationToken cancellationToken)
    {
        if (tailBytes > 0)
        {
            _ = stream.Seek(-tailBytes, SeekOrigin.End);
        }

        var text = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: false);
        if (tailBytes > 0)
        {
            _ = await text.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        }

        return text;
    }

    // A pattern that runs out of time on one hostile line (Cursor's prompt and timestamp patterns, 1 s) skips that line, never the file or the list.
    internal static void ReadLine(ILineReader reader, int number, string line, ParsedFile parsed)
    {
        try
        {
            reader.Read(number, line, parsed);
        }
        catch (RegexMatchTimeoutException)
        {
            parsed.SkippedLines++;
        }
    }

    /// <summary>Follows a file that is still being written.</summary>
    internal IFollowed Following(TranscriptFile file) => file.Provider == TranscriptProvider.Antigravity ? new FollowedAntigravity(file, Scrub) : new FollowedFile(file, this);

    /// <summary>The line rules of the file's provider; Antigravity has none, it is a database.</summary>
    internal ILineReader LineReader(TranscriptFile file) => file.Provider switch
    {
        TranscriptProvider.ClaudeCode => new ClaudeLineReader(file.IsSubagentByPlace, file.ModifiedAt, Scrub),
        TranscriptProvider.Codex => new CodexLineReader(file.ModifiedAt, Scrub),
        TranscriptProvider.Antigravity => throw new InvalidOperationException("Antigravity uses a database reader"),
        TranscriptProvider.Cursor => new CursorLineReader(file.IsSubagentByPlace, file.ModifiedAt, Scrub),
        _ => throw new ArgumentOutOfRangeException(nameof(file), file.Provider, "not a transcript provider"),
    };

    private string Scrub(string text) => redactor.Scrub(text).Text;
}
