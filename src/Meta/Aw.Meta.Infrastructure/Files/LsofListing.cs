using System.Globalization;
using System.Text;

namespace Aw.Meta.Infrastructure.Files;

/// <summary>
/// Reads one "lsof -F pcnRt" listing line by line and says which lines are worth keeping: every process (p, R, c) and, for each
/// process, the first path inside each asked directory. lsof has no path filter that is fast and tells "nothing held" from a failure
/// (+D exits 1 for both), and a busy machine lists far more open files elsewhere than in worktrees (#4895). It serves one listing.
/// </summary>
/// <param name="directories">The asked directories, normalized absolute paths.</param>
internal sealed class LsofListing(IReadOnlyList<string> directories)
{
    private static readonly UTF8Encoding _strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly List<string> _missing = [];
    private string _descriptor = string.Empty;
    private string _type = string.Empty;

    /// <summary>Why the listing is no answer, or null: a dropped line may then have been a path inside an asked directory.</summary>
    internal string? Refusal { get; private set; }

    /// <summary>The first text worth another scan, its path cut off, or null: any other on a numbered descriptor without a type, and on cwd or txt one that lsof could not read.</summary>
    internal string? Unread { get; private set; }

    /// <summary>A name with lsof's escapes undone (\\, \b, \f, \n, \r, \t and \xhh), or null when that can't be done.</summary>
    /// <param name="name">The name as lsof printed it.</param>
    /// <returns>The name, or null.</returns>
    internal static string? Decode(string name)
    {
        if (!name.Contains('\\', StringComparison.Ordinal))
        {
            return name;
        }

        var printed = Encoding.UTF8.GetBytes(name);
        var bytes = new List<byte>(printed.Length);
        for (var at = 0; at < printed.Length; at++)
        {
            if (printed[at] != '\\')
            {
                bytes.Add(printed[at]);
            }
            else if (Escape(printed.AsSpan(at + 1)) is (var value, var length))
            {
                bytes.Add(value);
                at += length;
            }
            else
            {
                return null;
            }
        }

        try
        {
            return _strictUtf8.GetString([.. bytes]);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    /// <summary>Takes the next line.</summary>
    /// <param name="line">The line, without its newline.</param>
    /// <returns>Whether to keep it.</returns>
    internal bool Keep(string line)
    {
        switch (line.Length > 0 ? line[0] : ' ')
        {
            case 'p':
                _missing.Clear();
                _missing.AddRange(directories);
                (_descriptor, _type) = (string.Empty, string.Empty);
                return true;
            case 'R' or 'c':
                return true;
            case 'f':
                (_descriptor, _type) = (line[1..], string.Empty);
                return false;
            case 't':
                _type = line[1..];
                return false;
            case 'n':
                return Name(line[1..]);
            default:
                return false;
        }
    }

    private bool Name(string name)
    {
        if (!name.StartsWith('/'))
        {
            Judge(name);
            return false;
        }

        if (Decode(name) is not { } path)
        {
            Refusal ??= "lsof printed a name that can't be decoded";
            return false;
        }

        return _missing.RemoveAll(directory => Within(directory, path)) > 0;
    }

    // Sockets, pipes and queues have names that are no paths (some are empty); a file's that isn't one is lsof saying it could not
    // read it. What cwd or txt could not give is never skipped: the next scan has to answer.
    private void Judge(string name)
    {
        var fixedDescriptor = _descriptor is "cwd" or "rtd" or "txt" or "twd";
        var file = fixedDescriptor || _type is "REG" or "DIR";
        if (!file && (name.Length == 0 || (_type.Length == 0 && (name is "(revoked)" || Unavailable(name)))))
        {
            return;
        }

        if ((fixedDescriptor && Unavailable(name)) || (!file && _type.Length == 0))
        {
            var slash = name.IndexOf('/', StringComparison.Ordinal);
            Unread ??= slash < 0 ? name : name[..slash] + "...";
        }
        else if (file || name.Contains("info error", StringComparison.Ordinal))
        {
            Refusal ??= "lsof gave a name that is not a path for a file it lists";
        }
    }

    // The descriptor closed or the process ended while lsof read it: "vnode: FD unavailable", "socket: process unavailable".
    private static bool Unavailable(string name)
    {
        var colon = name.IndexOf(": ", StringComparison.Ordinal);
        return colon > 0 && name[..colon].All(char.IsAsciiLetter) && name[(colon + 2)..] is "FD unavailable" or "process unavailable";
    }

    private static bool Within(string directory, string path) =>
        path.StartsWith(directory, StringComparison.Ordinal) && (path.Length == directory.Length || path[directory.Length] == '/');

    // The byte an escape stands for and how many characters follow the backslash.
    private static (byte Value, int Length)? Escape(ReadOnlySpan<byte> after) => after switch
    {
        [(byte)'\\', ..] => ((byte)'\\', 1),
        [(byte)'b', ..] => ((byte)'\b', 1),
        [(byte)'f', ..] => ((byte)'\f', 1),
        [(byte)'n', ..] => ((byte)'\n', 1),
        [(byte)'r', ..] => ((byte)'\r', 1),
        [(byte)'t', ..] => ((byte)'\t', 1),
        [(byte)'x', var high, var low, ..] when byte.TryParse([(char)high, (char)low], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value) => (value, 3),
        _ => null,
    };
}
