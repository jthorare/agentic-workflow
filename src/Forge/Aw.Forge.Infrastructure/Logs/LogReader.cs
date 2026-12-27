using System.Text;
using System.Text.RegularExpressions;
using Aw.Forge.Core.Pulls;
using Aw.Redaction;

namespace Aw.Forge.Infrastructure.Logs;

/// <summary>
/// Reads a log of any size into its excerpt: at most <see cref="MaxCharacters"/> are read, colour codes and GitHub's
/// timestamps are dropped, secrets are redacted on whole lines, and only then are lines picked and cut.
/// </summary>
internal sealed partial class LogReader(IRedactor redactor)
{
    private const int MaxCharacters = 50 * 1024 * 1024;
    private const int MaxRawLine = 16 * 1024;
    private const int Chunk = 32 * 1024;

    private readonly LogDigest _digest = new();
    private readonly StringBuilder _line = new();
    private readonly StringBuilder _chunk = new();
    private int _read;
    private bool _long;

    /// <summary>The excerpt of a log that is already in memory.</summary>
    internal static CheckExcerpt Of(string log, IRedactor redactor)
    {
        var reader = new LogReader(redactor);
        reader.Write(log);
        return reader.Finish();
    }

    /// <summary>The excerpt of a log as it arrives.</summary>
    internal static async Task<CheckExcerpt> Read(Stream log, IRedactor redactor, CancellationToken cancellationToken)
    {
        var reader = new LogReader(redactor);
        using var text = new StreamReader(log, Encoding.UTF8);
        var buffer = new char[8192];
        while (reader._read < MaxCharacters && await text.ReadAsync(buffer, cancellationToken).ConfigureAwait(false) is var count and > 0)
        {
            reader.Write(buffer.AsSpan(0, count));
        }

        return reader.Finish();
    }

    private void Write(ReadOnlySpan<char> text)
    {
        foreach (var c in text)
        {
            _read++;
            if (c == '\n')
            {
                EndLine();
            }
            else if (_line.Length < MaxRawLine)
            {
                _ = _line.Append(c);
            }
            else
            {
                _long = true;
            }
        }
    }

    private CheckExcerpt Finish()
    {
        var stopped = _read >= MaxCharacters;
        if (_line.Length > 0)
        {
            EndLine();
        }

        Flush();
        var excerpt = _digest.Finish();
        return excerpt with { Cut = excerpt.Cut || stopped };
    }

    private void EndLine()
    {
        var line = _line.ToString().TrimEnd('\r');
        if (_long)
        {
            // why: a cut through a token would leave a part that no redaction rule knows, so the word at the cut goes too
            line = line[..(line.LastIndexOf(' ') + 1)] + "[cut] ";
        }

        _ = _line.Clear();
        _long = false;
        line = Noise.Replace(line, string.Empty);
        if (Chatter.IsMatch(line))
        {
            return;
        }

        _ = _chunk.Append(line).Append('\n');
        if (_chunk.Length >= Chunk && (_chunk.Length >= 2 * Chunk || !OpensAKey()))
        {
            Flush();
        }
    }

    // why: a private key spans lines and is only known whole
    private bool OpensAKey()
    {
        var text = _chunk.ToString();
        return text.LastIndexOf("-----BEGIN ", StringComparison.Ordinal) > text.LastIndexOf("-----END ", StringComparison.Ordinal);
    }

    private void Flush()
    {
        if (_chunk.Length == 0)
        {
            return;
        }

        var clean = redactor.Scrub(_chunk.ToString(0, _chunk.Length - 1)).Text;
        _ = _chunk.Clear();
        foreach (var line in clean.Split('\n'))
        {
            _digest.Add(line);
        }
    }

    // why: a log that went through a tool which shows the escape byte has "^[" in its place
    [GeneratedRegex(@"(\x1b|\^\[)\[[0-9;?]*[ -/]*[@-~]|^\d{4}-\d\d-\d\dT[\d:.]+Z ", RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Noise { get; }

    // why: a test run says each project that passed, and our CI says its temp space; neither explains a failure
    [GeneratedRegex(@"\.dll \(net[^)]*\) passed \(|^shm-tmp: ", RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Chatter { get; }
}
