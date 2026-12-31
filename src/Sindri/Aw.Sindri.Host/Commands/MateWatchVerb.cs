using System.Globalization;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Contracts.Boards.Http;
using Aw.Sindri.Contracts.Projects.Http;
using Aw.Sindri.Core;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri mate watch --until-event [--after CURSOR] [--for DURATION] [--json]' (issue 5730): waits for one batch, prints it with its cursor and exits. Passing the
/// cursor as --after on the next watch acknowledges the batch. It never starts the control plane. Exit 0 a batch or history, 1 --for passed (silent), 2 usage or a
/// refused cursor, 3 another watch runs, 4 the connection broke or Sindri is not running and stayed so for ten minutes (a restart is ridden out), 5 the progress or the scan
/// store can't be used.
/// </summary>
internal sealed class MateWatchVerb(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>> ensureRunning, TimeSpan? patience = null, TimeSpan? pause = null)
{
    // why: the Mate stops watching for good on exit 4, so a restart of Sindri must not reach it
    private readonly TimeSpan _patience = patience ?? TimeSpan.FromMinutes(10);
    private readonly TimeSpan _pause = pause ?? TimeSpan.FromSeconds(2);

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

        var (answer, unreachable) = await Ask(parsed.After, parsed.For, ct).ConfigureAwait(false);
        if (unreachable)
        {
            // why: exit 1 alone reads as a quiet watch; this one saw nothing because nothing answered
            _ = await output.Error(SindriErrors.NotRunning.With("--for passed while Sindri was unreachable: " + answer.Error.Message)).ConfigureAwait(false);
            return 1;
        }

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

    // the same cursor is safe to send again: what it acknowledges stays acknowledged, and a batch nobody received is replayed.
    // --for is one limit for the whole watch, not one per try; Unreachable says it passed during an outage.
    private async Task<(Result<ApiAnswer<MateBatch>> Answer, bool Unreachable)> Ask(string? after, TimeSpan? limit, CancellationToken ct)
    {
        var since = TimeProvider.System.GetTimestamp();
        var left = limit;
        while (true)
        {
            var down = await ensureRunning(false, ct).ConfigureAwait(false);
            var answer = down is null ? await client.Get<MateBatch>(Route(after, left), ct).ConfigureAwait(false) : down;
            var elapsed = TimeProvider.System.GetElapsedTime(since);
            if (!answer.IsError || ExitCode(answer.Error) != 4)
            {
                return (answer, false);
            }

            if (limit - elapsed <= _pause)
            {
                return (answer, true);
            }

            if (elapsed >= _patience)
            {
                return (answer, false);
            }

            await Task.Delay(_pause, TimeProvider.System, ct).ConfigureAwait(false);
            left = limit - TimeProvider.System.GetElapsedTime(since);
            if (left <= TimeSpan.Zero)
            {
                return (answer, true);
            }
        }
    }

    // why: whole seconds, rounded up, so a try never asks for 0
    private static string Route(string? after, TimeSpan? left)
    {
        string?[] query = [after, left is { } rest ? string.Create(CultureInfo.InvariantCulture, $"for={(long)Math.Ceiling(rest.TotalSeconds)}") : null];
        var joined = string.Join('&', query.OfType<string>());
        return joined.Length == 0 ? "/sindri/mate/events" : "/sindri/mate/events?" + joined;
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

    private static (string? After, TimeSpan? For, bool Json)? Parse(string[] args)
    {
        if (Flags(args) is not { } values || !values.ContainsKey("--until-event") || !After(values, out var after) || !For(values, out var limit))
        {
            return null;
        }

        return (after, limit, values.ContainsKey("--json"));
    }

    // each flag once, and '--after' and '--for' with a value; null for anything else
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

    private static bool After(Dictionary<string, string> values, out string? query)
    {
        query = null;
        if (!values.TryGetValue("--after", out var text))
        {
            return true;
        }

        if (!long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var after))
        {
            return false;
        }

        query = string.Create(CultureInfo.InvariantCulture, $"after={after}");
        return true;
    }

    // '30s', '5m' or '2h'
    private static bool For(Dictionary<string, string> values, out TimeSpan? limit)
    {
        limit = null;
        if (!values.TryGetValue("--for", out var text))
        {
            return true;
        }

        var unit = text.Length == 0 ? 0 : text[^1] switch { 's' => 1, 'm' => 60, 'h' => 3600, _ => 0 };
        if (unit == 0 || !int.TryParse(text.AsSpan(0, text.Length - 1), NumberStyles.None, CultureInfo.InvariantCulture, out var count) || count == 0)
        {
            return false;
        }

        limit = TimeSpan.FromSeconds((long)count * unit);
        return true;
    }
}
