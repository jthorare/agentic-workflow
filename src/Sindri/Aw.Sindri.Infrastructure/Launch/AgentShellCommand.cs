namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>Reads the command an agent runs out of the shell it runs it in: Claude Code wraps it as <c lang="bash">bash -c … eval 'the command' …</c>, others pass it after -c or -lc.</summary>
internal static class AgentShellCommand
{
    private const string Eval = "&& eval '";
    private const string Quote = "'\\''";          // how a ' stands inside '…'
    private const string LongQuote = "'\"'\"'";     // the other way to write it
    private static readonly string[] _shells = ["bash", "sh", "zsh", "dash", "fish"];
    private static readonly string[] _flags = ["-c", "-lc"];

    /// <summary>The command, or null when the line is no shell that runs one.</summary>
    /// <param name="line">The process's arguments joined by spaces.</param>
    internal static string? Of(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var words = line.Split(' ', 3);
        if (words.Length < 3 || !_shells.Contains(words[0][(words[0].LastIndexOf('/') + 1)..], StringComparer.Ordinal) || !_flags.Contains(words[1], StringComparer.Ordinal))
        {
            return null;
        }

        // why: a hook of the agent is a shell too; it runs for a moment and is no command of the agent
        var text = words[2];
        if (text.StartsWith(TurnHookCommands.Guard, StringComparison.Ordinal))
        {
            return null;
        }

        var at = text.IndexOf(Eval, StringComparison.Ordinal);
        return at < 0 ? text : Unquoted(text[(at + Eval.Length)..]);
    }

    // up to the quote that closes the text
    private static string Unquoted(string rest)
    {
        var from = 0;
        while (rest.IndexOf('\'', from) is var at and >= 0)
        {
            var escaped = new[] { Quote, LongQuote }.FirstOrDefault(q => rest.AsSpan(at).StartsWith(q, StringComparison.Ordinal));
            if (escaped is null)
            {
                return rest[..at].Replace(Quote, "'", StringComparison.Ordinal).Replace(LongQuote, "'", StringComparison.Ordinal);
            }

            from = at + escaped.Length;
        }

        return rest;
    }
}
