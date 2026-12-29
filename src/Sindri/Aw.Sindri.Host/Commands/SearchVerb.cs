using System.Globalization;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Features.Search;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri search &lt;words&gt; [--json] [--fence|--no-fence]' (issue 6088): a client of GET /sindri/search that never starts the control plane. Titles and state names are other
/// people's text, so the verb asks the server for '?fence=1' when stdout isn't a terminal (an agent reading it) or with --fence.
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="output">Where the verb writes.</param>
/// <param name="ensureRunning">Names why the control plane can't be asked; null: don't check.</param>
/// <param name="stdoutIsTerminal">Whether stdout is a terminal; the default asks the console.</param>
internal sealed class SearchVerb(ControlPlaneClient client, Output output, Func<CancellationToken, Task<Error?>>? ensureRunning = null, Func<bool>? stdoutIsTerminal = null)
{
    internal const string Usage = "usage: sindri search <words> [--json] [--fence|--no-fence]";

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (Parse(args) is not { } line)
        {
            return await output.Error(SindriErrors.InvalidInput.With(Usage)).ConfigureAwait(false);
        }

        if (line.Words.Length > SearchRequest.LongestQ)
        {
            return await output.Error(SindriErrors.InvalidInput.With(SearchRequest.TooLong)).ConfigureAwait(false);
        }

        var down = ensureRunning is null ? null : await ensureRunning(ct).ConfigureAwait(false);
        if (down is not null)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var fence = Fenced(line.Fence);
        var path = "/sindri/search" + UrlQuery.Of([("q", line.Words), ("fence", fence ? "1" : null)]);
        var answer = await client.Get<SearchResponse>(path, ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        return line.Json ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false) : await output.Text(Text(answer.Value.Value), 0).ConfigureAwait(false);
    }

    // why: text that no terminal shows may be read by an agent
    private bool Fenced(bool? asked) => asked ?? !(stdoutIsTerminal?.Invoke() ?? !Console.IsOutputRedirected);

    /// <summary>Parses the words after 'sindri', or null when there is nothing to find or a flag is unknown.</summary>
    internal static (string Words, bool Json, bool? Fence)? Parse(string[] args)
    {
        var json = false;
        bool? fence = null;
        List<string> words = [];
        foreach (var word in args.Skip(1))
        {
            switch (word)
            {
                case "--json":
                    json = true;
                    break;
                case "--fence" or "--no-fence":
                    fence = string.Equals(word, "--fence", StringComparison.Ordinal);
                    break;
                default:
                    if (word.StartsWith("--", StringComparison.Ordinal))
                    {
                        return null;
                    }

                    words.Add(word);
                    break;
            }
        }

        return words.Count == 0 ? null : (string.Join(' ', words), json, fence);
    }

    internal static string Text(SearchResponse found)
    {
        ArgumentNullException.ThrowIfNull(found);
        var text = new StringBuilder(found is { PullRequests.Count: 0, Issues.Count: 0, Failed.Count: 0 } ? "nothing found\n" : string.Empty);
        foreach (var pull in found.PullRequests)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"{SafeLine(pull.Repo)}#{pull.Number}  {SafeLine(pull.Title)}");
            _ = pull.Url is { } url ? text.Append("  ").Append(SafeLine(url)) : text;
            _ = text.Append('\n');
        }

        foreach (var issue in found.Issues)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"{SafeLine(issue.Key)}  [{SafeLine(issue.State)}] {SafeLine(issue.Title)}\n");
        }

        return (found.Failed.Count == 0 ? text : text.Append("could not read: ").AppendJoin(", ", found.Failed).Append('\n')).ToString();
    }

    // why: the server already cuts titles; this limit is above what one of them can grow to when escaped, so a fence keeps its closing tag
    private static string SafeLine(string text) => SafeText.Line(SafeText.Escape(text), 4000);
}
