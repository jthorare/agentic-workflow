using System.Globalization;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Contracts.Context.Http;
using Aw.Sindri.Contracts.Projects.Http;
using Aw.Sindri.Contracts.Workflows.Http;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Text;
using WorkflowRunId = Aw.Sindri.Contracts.Ids.WorkflowRunId;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri wf wait &lt;run&gt; [--timeout D] [--after N] [--json]' (issue 6379): a client of GET /sindri/workflow-runs/{run}/wait that returns when the run asks something or ends. It never starts
/// the control plane, and it waits out a restart once it has reached it. Exit 0 an answer ('run it again' included), 1 Sindri is not running, 2 usage or a refused run.
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="output">Where the verb writes.</param>
/// <param name="pause">The pause before another try; 2 s when null.</param>
internal sealed class WfWaitVerb(ControlPlaneClient client, Output output, TimeSpan? pause = null)
{
    internal const string Usage = "usage: sindri wf wait <run> [--timeout 5m] [--after <version>] [--json]";

    private readonly TimeSpan _pause = pause ?? TimeSpan.FromSeconds(2);

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (Parse(args) is not { } parsed)
        {
            return await output.Error(SindriErrors.InvalidInput.With(Usage)).ConfigureAwait(false);
        }

        var answer = await Wait(parsed, ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        if (!parsed.Json)
        {
            return await output.Text(Render(answer.Value.Value), 0).ConfigureAwait(false);
        }

        return answer.Value.Body.IsEmpty
            ? await output.Json(answer.Value.Value, 0).ConfigureAwait(false)
            : await output.Raw(answer.Value.Body, 0).ConfigureAwait(false);
    }

    // one limit for the whole wait: an answer with nothing to say, a stopping Sindri and a lost connection are all tried again until it passes.
    // why: the first try blocks one second at most, so a Sindri that was never there is an error like any read, not a 'run it again' a script would loop on
    private async Task<Result<ApiAnswer<WaitForWorkflowRunResponse>>> Wait(Arguments wanted, CancellationToken ct)
    {
        var limit = TimeSpan.FromSeconds(wanted.Seconds);
        var since = TimeProvider.System.GetTimestamp();
        var left = limit;
        var began = false;
        while (true)
        {
            var answer = await client.Get<WaitForWorkflowRunResponse>(Route(wanted, began ? left : TimeSpan.FromSeconds(1)), ct).ConfigureAwait(false);
            if (answer.IsError && !(began && Away(answer.Error)))
            {
                return answer;
            }

            began = true;
            if (!answer.IsError && !answer.Value.Value.TimedOut)
            {
                return answer;
            }

            left = limit - TimeProvider.System.GetElapsedTime(since);
            if (left <= _pause)
            {
                return answer.IsError ? Gone(wanted) : answer;
            }

            await BeforeRetry(answer, ct).ConfigureAwait(false);
        }
    }

    // a run that goes on is asked again at once; a lost or stopping Sindri after a pause
    private Task BeforeRetry(Result<ApiAnswer<WaitForWorkflowRunResponse>> answer, CancellationToken ct) =>
        answer.IsError || string.Equals(answer.Value.Value.Reason, WaitForWorkflowRunResponse.Stopping, StringComparison.Ordinal) ? Task.Delay(_pause, TimeProvider.System, ct) : Task.CompletedTask;

    private static bool Away(Error error) => error.Code == SindriErrors.NotRunning.Code || error.Code == SindriErrors.ApiTimeout.Code;

    private static ApiAnswer<WaitForWorkflowRunResponse> Gone(Arguments wanted) =>
        new(WaitForWorkflowRunResponse.CallAgain(wanted.Run, WaitForWorkflowRunResponse.Unreachable, wanted.Seconds), ReadOnlyMemory<byte>.Empty);

    // why: whole seconds, rounded up, so a try never asks for 0; a call cap (AW_SINDRI_CLI_TIMEOUT) shortens each try, not the wait
    private string Route(Arguments wanted, TimeSpan left)
    {
        var seconds = (long)Math.Clamp(Math.Ceiling(left.TotalSeconds), 1, wanted.Seconds);
        if (client.CallTimeout != Timeout.InfiniteTimeSpan)
        {
            seconds = Math.Min(seconds, Math.Max(1, (long)client.CallTimeout.TotalSeconds - 2));
        }

        var after = wanted.After is { } seen ? string.Create(CultureInfo.InvariantCulture, $"&after={seen}") : string.Empty;
        return string.Create(CultureInfo.InvariantCulture, $"/sindri/workflow-runs/{Uri.EscapeDataString(wanted.Run.Value)}/wait?timeoutSeconds={seconds}{after}");
    }

    private static string Render(WaitForWorkflowRunResponse answer)
    {
        var text = new StringBuilder();
        var run = answer.Run.Value;
        if (answer.TimedOut)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"{run}  no question and no end yet ({answer.Reason}); run it again\n");
            return text.ToString();
        }

        _ = text.Append(CultureInfo.InvariantCulture, $"{run}  {answer.Status}\n");
        if (answer.Error is { } error)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"error: {SafeText.Escape(error)}\n");
        }

        if (answer.Outcome is { } outcome)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"outcome: {SafeText.Escape(outcome.Kind)} (said by {SafeText.Escape(outcome.By)})  {SafeText.Escape(outcome.Text)}\n");
        }

        if (answer.Outputs is { } outputs)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"outputs: {SafeText.Escape(outputs.ToJsonString())}\n");
        }

        foreach (var question in answer.Questions)
        {
            Append(text, question);
        }

        if (answer.Questions.Count > 0)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"wait again: sindri wf wait {run} --after {answer.Questions.Max(static q => q.Ask)}\n");
        }

        return text.ToString();
    }

    private static void Append(StringBuilder text, WaitedQuestion question)
    {
        var run = question.Run.Value;
        var item = question.Item is { } at ? string.Create(CultureInfo.InvariantCulture, $" --item {at}") : string.Empty;
        _ = text.Append(CultureInfo.InvariantCulture, $"question {run}/{question.Node.Value} (version {question.Ask}): {SafeText.Escape(question.Question)}\n");
        if (question.Observed is { } observed)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"  observed: {SafeText.Escape(observed)}\n");
        }

        if (question.Choices.Count > 0)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"  choices: {SafeText.Escape(string.Join(", ", question.Choices))}\n");
        }

        if (question.Recommended is { } recommended)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"  recommended: {SafeText.Escape(recommended)}\n");
        }

        var how = question.Choices.Count > 0 ? "--choice <choice>" : "--text <text>";
        _ = text.Append(CultureInfo.InvariantCulture, $"  answer: sindri answer {run}/{question.Node.Value} {how}{item}\n");
    }

    // the run first, then the flags in any order
    private static Arguments? Parse(string[] args)
    {
        if (args is not [var first, ..] || !WorkflowRunId.TryFrom(first, out var run))
        {
            return null;
        }

        Arguments? wanted = new(run, WaitForWorkflowRunRequest.DefaultTimeoutSeconds, After: null, Json: false);
        for (var i = 1; i < args.Length && wanted is not null; i++)
        {
            var flag = args[i];
            wanted = Read(wanted, flag, i + 1 < args.Length ? args[i + 1] : string.Empty);
            i += string.Equals(flag, "--timeout", StringComparison.Ordinal) || string.Equals(flag, "--after", StringComparison.Ordinal) ? 1 : 0;
        }

        return wanted;
    }

    // null for an unknown flag or a bad value
    private static Arguments? Read(Arguments wanted, string flag, string value) => flag switch
    {
        "--json" => wanted with { Json = true },
        "--timeout" => Seconds(value) is { } seconds ? wanted with { Seconds = seconds } : null,
        "--after" => long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var seen) ? wanted with { After = seen } : null,
        _ => null,
    };

    // '90', '90s' or '5m', from 1 second to 10 minutes
    private static int? Seconds(string text)
    {
        var minutes = text.EndsWith('m');
        var digits = minutes || text.EndsWith('s') ? text[..^1] : text;
        if (!int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var count))
        {
            return null;
        }

        var seconds = count * (minutes ? 60L : 1L);
        return seconds is >= 1 and <= WaitForWorkflowRunRequest.MaxTimeoutSeconds ? (int)seconds : null;
    }

    private sealed record Arguments(WorkflowRunId Run, int Seconds, long? After, bool Json);
}
