using System.Globalization;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Contracts.Home.Http;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Digests;
using Aw.Sindri.Core.Text;
using DigestEntry = Aw.Sindri.Contracts.Home.Http.DigestEntry;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri digest [--json] [--fence|--no-fence]' (issue 5255): a client of GET /sindri/digest that never starts the control plane. Titles and project headings can hold text from outside, so
/// the verb asks the server for '?fence=1' when stdout isn't a terminal (an agent reading it) or with --fence, for both JSON and text output.
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="output">Where the verb writes.</param>
/// <param name="ensureRunning">Names why the control plane can't be asked; null: don't check.</param>
/// <param name="stdoutIsTerminal">Whether stdout is a terminal; the default asks the console.</param>
internal sealed class DigestVerb(ControlPlaneClient client, Output output, Func<CancellationToken, Task<Error?>>? ensureRunning = null, Func<bool>? stdoutIsTerminal = null)
{
    internal const string Usage = "usage: sindri digest [--json] [--fence|--no-fence]";

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (Parse(args) is not { } line)
        {
            return await output.Error(SindriErrors.InvalidInput.With(Usage)).ConfigureAwait(false);
        }

        var down = ensureRunning is null ? null : await ensureRunning(ct).ConfigureAwait(false);
        if (down is not null)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var fence = line.Fence ?? !(stdoutIsTerminal?.Invoke() ?? !Console.IsOutputRedirected);
        var path = fence ? "/sindri/digest?fence=1" : "/sindri/digest";
        var answer = await client.Get<GetDigestResponse>(path, ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        return line.Json ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false) : await output.Text(Text(answer.Value.Value), 0).ConfigureAwait(false);
    }

    /// <summary>Parses the words after 'sindri', or null when one is unknown.</summary>
    internal static (bool Json, bool? Fence)? Parse(string[] words)
    {
        var json = false;
        bool? fence = null;
        foreach (var word in words.Skip(1))
        {
            switch (word)
            {
                case "--json":
                    json = true;
                    break;
                case "--fence" or "--no-fence":
                    fence = word == "--fence";
                    break;
                default:
                    return null;
            }
        }

        return (json, fence);
    }

    internal static string Text(GetDigestResponse digest)
    {
        ArgumentNullException.ThrowIfNull(digest);
        var text = new StringBuilder(digest is { Enabled: true, NextDue: { } next } ? $"digest on, next {Time(next)} ({digest.Timezone})\n" : "digest off (turn it on: sindri profile set digest.enabled true)\n");
        if (digest.Latest is not { } latest)
        {
            return text.Append("nothing delivered yet\n").ToString();
        }

        _ = text.Append(CultureInfo.InvariantCulture, $"delivered {Time(latest.At)}, since {Time(latest.Since)}\n");
        foreach (var group in latest.Groups)
        {
            _ = text.Append(group.Project is { } project ? SafeLine(project) : "no project").Append('\n');
            Lines(text, "decision ", group.Decisions);
            Lines(text, "failure  ", group.Failures);
            Lines(text, "recovered", group.Recoveries);
        }

        return (latest.Omitted > 0 ? text.Append(CultureInfo.InvariantCulture, $"{latest.Omitted} more not shown\n") : text).ToString();
    }

    private static void Lines(StringBuilder text, string what, IReadOnlyList<DigestEntry> lines)
    {
        foreach (var line in lines)
        {
            _ = text.Append("  ").Append(what).Append(' ').Append(SafeLine(line.Title));
            _ = line.New ? text.Append("  (new)") : text;
            _ = line.Failures > 1 ? text.Append(CultureInfo.InvariantCulture, $"  ({line.Failures} times)") : text;
            _ = text.Append("  ").Append(SafeText.Line(SafeText.Escape(line.Route), 400)).Append('\n');
        }
    }

    private static string Time(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture);

    // why: server-fenced titles add the <untrusted> wrapper around already-bounded titles, so allow room for the wrapper without truncating its closing tag
    private static string SafeLine(string text) => SafeText.Line(SafeText.Escape(text), 600);
}
