using System.Globalization;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Features.Mate;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri mate watch --until-event [--after CURSOR] [--for DURATION] [--json]' (issue 5730): waits for one batch, prints it with its cursor and exits. Passing the
/// cursor as --after on the next watch acknowledges the batch. It never starts the control plane. Exit 0 a batch or history, 1 --for passed (silent), 2 usage or a
/// refused cursor, 3 another watch runs, 4 the connection broke or Sindri is not running, 5 the progress or the scan store can't be used.
/// </summary>
internal sealed class MateWatchVerb(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>> ensureRunning)
{
    internal const string Usage = "mate watch --until-event [--after CURSOR] [--for DURATION] [--json]";

    // why: in MateEventKind's order
    private static readonly string[] _words =
    [
        "run succeeded", "run failed", "run cancelled", "agent waiting", "moved", "link conflicted", "pr bound", "move blocked", "decision opened", "question opened",
        "pr merged", "pr reviewed", "pr checks", "pr conflicting",
    ];

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        if (Parse(args) is not { } parsed)
        {
            _ = await output.Error(SindriErrors.InvalidInput.With("usage: sindri " + Usage)).ConfigureAwait(false);
            return 2;
        }

        if (await ensureRunning(false, ct).ConfigureAwait(false) is { } down)
        {
            _ = await output.Error(down).ConfigureAwait(false);
            return 4;
        }

        var answer = await client.Get<MateBatch>("/sindri/mate/events" + parsed.Query, ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            _ = await output.Error(answer.Error).ConfigureAwait(false);
            return ExitCode(answer.Error);
        }

        if (answer.Value.Value.TimedOut)
        {
            return 1;
        }

        return parsed.Json ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false) : await output.Text(Render(answer.Value.Value), 0).ConfigureAwait(false);
    }

    private static int ExitCode(Error error)
    {
        if (string.Equals(error.Code, SindriErrors.MateWatchBusy.Code, StringComparison.Ordinal))
        {
            return 3;
        }

        if (string.Equals(error.Code, SindriErrors.MateProgressInvalid.Code, StringComparison.Ordinal) || string.Equals(error.Code, SindriErrors.MateScanFailed.Code, StringComparison.Ordinal))
        {
            return 5;
        }

        return error.Kind == ErrorKind.Invalid ? 2 : 4;
    }

    private static string Render(MateBatch batch)
    {
        var text = new StringBuilder();
        foreach (var e in batch.Events)
        {
            var card = e.Card is { } id ? id.Value : "-";
            _ = text.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{e.Sequence} {card} {_words[(int)e.Kind]} {e.Subject} {e.Code}").TrimEnd());
        }

        if (batch.Cursor is { } cursor)
        {
            _ = text.AppendLine(string.Create(CultureInfo.InvariantCulture, $"cursor {cursor}"));
        }

        if (batch.HistoryAfter is { } more)
        {
            _ = text.AppendLine(string.Create(CultureInfo.InvariantCulture, $"historyAfter {more}"));
        }

        return text.ToString();
    }

    private static (string Query, bool Json)? Parse(string[] args)
    {
        var query = new List<string>();
        if (Flags(args) is not { } values || !values.ContainsKey("--until-event") || !AddAfter(values, query) || !AddFor(values, query))
        {
            return null;
        }

        return (query.Count == 0 ? string.Empty : "?" + string.Join('&', query), values.ContainsKey("--json"));
    }

    // each flag once, with its value when it takes one; null on anything else
    private static Dictionary<string, string>? Flags(string[] args)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < args.Length; i++)
        {
            var takesValue = string.Equals(args[i], "--after", StringComparison.Ordinal) || string.Equals(args[i], "--for", StringComparison.Ordinal);
            var isFlag = string.Equals(args[i], "--until-event", StringComparison.Ordinal) || string.Equals(args[i], "--json", StringComparison.Ordinal);
            if ((!takesValue && !isFlag) || (takesValue && i + 1 >= args.Length) || !values.TryAdd(args[i], takesValue ? args[++i] : string.Empty))
            {
                return null;
            }
        }

        return values;
    }

    private static bool AddAfter(Dictionary<string, string> values, List<string> query)
    {
        if (!values.TryGetValue("--after", out var text))
        {
            return true;
        }

        if (!long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var after))
        {
            return false;
        }

        query.Add(string.Create(CultureInfo.InvariantCulture, $"after={after}"));
        return true;
    }

    // '30s', '5m' or '2h'
    private static bool AddFor(Dictionary<string, string> values, List<string> query)
    {
        if (!values.TryGetValue("--for", out var text))
        {
            return true;
        }

        var unit = text.Length == 0 ? 0 : text[^1] switch { 's' => 1, 'm' => 60, 'h' => 3600, _ => 0 };
        if (unit == 0 || !int.TryParse(text.AsSpan(0, text.Length - 1), NumberStyles.None, CultureInfo.InvariantCulture, out var count) || count == 0)
        {
            return false;
        }

        query.Add(string.Create(CultureInfo.InvariantCulture, $"for={(long)count * unit}"));
        return true;
    }
}
