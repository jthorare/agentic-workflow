using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Features.RunReviewAction;
using Aw.Sindri.Features.SendReviewFix;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri review fix' and 'sindri review action' (#4859): thin clients of POST /sindri/reviews/{owner}/{repo}/{number}/fix and .../action.
/// Owner-only rules stay on the route: a session calling 'review action' gets SND-AUTH-002.
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="output">Where answers go.</param>
/// <param name="ensureRunning">Starts serve when allowed or checks it is up.</param>
internal sealed class ReviewWriteVerbs(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>> ensureRunning)
{
    internal const string FixUsage = "review fix <pr> <text> --head <sha> [--kind check|requirement|line] [--source <id>] [--file <path>] [--line <n>] [--side new|old] [--item <id>] [--json] [--no-start]";
    internal const string ActionUsage = "review action <pr> <command> --head <branch> --base <branch> [--url <url>] [--json] [--no-start]";

    internal async Task<int> Fix(string[] args, CancellationToken ct)
    {
        if (ReviewFixArgs.Parse(args) is not { } parsed)
        {
            return await output.Error(SindriErrors.InvalidInput.With("usage: sindri " + FixUsage)).ConfigureAwait(false);
        }

        if (await ensureRunning(!parsed.NoStart, ct).ConfigureAwait(false) is { } down)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var route = string.Create(CultureInfo.InvariantCulture, $"/sindri/reviews/{parsed.Pull.Owner}/{parsed.Pull.Repo}/{parsed.Pull.Number}/fix");
        var sent = await client.Post<ReviewFixBody, SendReviewFixResponse>(route, parsed.Body, ct).ConfigureAwait(false);
        if (sent.IsError)
        {
            return await output.Error(sent.Error).ConfigureAwait(false);
        }

        return parsed.Json ? await output.Raw(sent.Value.Body, 0).ConfigureAwait(false) : await output.Text(FixText(sent.Value.Value), 0).ConfigureAwait(false);
    }

    internal async Task<int> Action(string[] args, CancellationToken ct)
    {
        if (ReviewActionArgs.Parse(args) is not { } parsed)
        {
            return await output.Error(SindriErrors.InvalidInput.With("usage: sindri " + ActionUsage)).ConfigureAwait(false);
        }

        if (await ensureRunning(!parsed.NoStart, ct).ConfigureAwait(false) is { } down)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var route = string.Create(CultureInfo.InvariantCulture, $"/sindri/reviews/{parsed.Pull.Owner}/{parsed.Pull.Repo}/{parsed.Pull.Number}/action");
        var sent = await client.Post<ReviewActionBody, RunReviewActionResponse>(route, parsed.Body, ct).ConfigureAwait(false);
        if (sent.IsError)
        {
            return await output.Error(sent.Error).ConfigureAwait(false);
        }

        var code = sent.Value.Value is { Ran: true, ExitCode: 0 } ? 0 : 1;
        return parsed.Json ? await output.Raw(sent.Value.Body, code).ConfigureAwait(false) : await output.Text(ActionText(sent.Value.Value), code).ConfigureAwait(false);
    }

    private static string FixText(SendReviewFixResponse answer)
    {
        var posted = answer.Posted ? "thread posted" : answer.PostCode is { } code ? $"thread not posted ({code}: {answer.PostError})" : "no thread posted";
        var target = answer.Session is { } session ? $"{answer.Went} ({session})" : answer.Went;
        var line = $"{answer.ItemId.Value} sent: {posted}, {target}\n";
        return answer.FileError is { } note ? line + note + "\n" : line;
    }

    private static string ActionText(RunReviewActionResponse answer)
    {
        var head = answer.TimedOut ? "timed out" : string.Create(CultureInfo.InvariantCulture, $"exited {answer.ExitCode}");
        return string.IsNullOrEmpty(answer.Output) ? head + "\n" : $"{head}\n{answer.Output.TrimEnd('\n')}\n";
    }
}
