using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Features.SendReviewFix;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri review fix &lt;pr&gt; &lt;text&gt;' and 'sindri review post …' (#4859): the CLI forms the SendReviewFix and PostOwnerReview catalog rows name. 'fix' is a client of
/// POST /sindri/reviews/{owner}/{repo}/{number}/fix: the PR is 'owner/repo#number' (or 'owner/repo/number'), the head defaults to the PR's current head from the page, and the owner or an
/// agent session may send it. 'post' waits for its route (#3099).
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="output">Where the verbs write.</param>
/// <param name="ensureRunning">Starts the control plane (true: this verb may launch it) or names why not; null: never start it.</param>
internal sealed class ReviewVerbs(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>>? ensureRunning = null)
{
    internal const string Usage = "usage: sindri review fix <pr> <text> [--kind check|requirement|line] [--head <sha>] [--source <id>] [--path <file> --line <n> [--side new|old]] [--item <id>] [--json] | sindri review post <pr> <approve|request-changes> <text>   (<pr> is owner/repo#number)";

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        return args switch
        {
            [_, "fix", var pr, var text, .. var rest] => await Fix(pr, text, rest, ct).ConfigureAwait(false),
            [_, "post", ..] => await output.Error(SindriErrors.InvalidInput.With("'sindri review post' needs the owner-review route (#3099), which this build doesn't have yet (fix: post the review on the PR's page in the app)")).ConfigureAwait(false),
            _ => await output.Error(SindriErrors.InvalidInput.With(Usage)).ConfigureAwait(false),
        };
    }

    private async Task<int> Fix(string pr, string text, string[] rest, CancellationToken ct)
    {
        var parsed = ReviewFixArguments.Parse(pr, text, rest);
        if (parsed is null)
        {
            return await output.Error(SindriErrors.InvalidInput.With(Usage)).ConfigureAwait(false);
        }

        var down = ensureRunning is null ? null : await ensureRunning(true, ct).ConfigureAwait(false);
        if (down is not null)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var route = $"/sindri/reviews/{Uri.EscapeDataString(parsed.Owner)}/{Uri.EscapeDataString(parsed.Repo)}/{parsed.Number.ToString(CultureInfo.InvariantCulture)}";
        var head = parsed.Head;
        if (head is null)
        {
            var page = await client.Get<ReviewPageModel>(route, ct).ConfigureAwait(false);
            if (page.IsError)
            {
                return await output.Error(page.Error).ConfigureAwait(false);
            }

            head = page.Value.Value.Pr.Head.Sha;
        }

        var body = new ReviewFixBody(parsed.Kind, parsed.Text, head, parsed.Source, parsed.Path, parsed.Line, parsed.Side, parsed.Item);
        var sent = await client.Post<ReviewFixBody, SendReviewFixResponse>(route + "/fix", body, ct).ConfigureAwait(false);
        if (sent.IsError)
        {
            return await output.Error(sent.Error).ConfigureAwait(false);
        }

        return parsed.Json ? await output.Raw(sent.Value.Body, 0).ConfigureAwait(false) : await output.Text(Lines(sent.Value.Value), 0).ConfigureAwait(false);
    }

    private static string Lines(SendReviewFixResponse sent)
    {
        var thread = sent.Posted ? "thread posted" : sent.PostError is { } why ? "thread not posted: " + why : "no thread (not your PR)";
        var where = sent.Session is { } session ? $"{sent.Went} ({session})" : sent.Went;
        return $"fix task {sent.ItemId.Value} made; {thread}; went to {where}\n" + (sent.FileError is { } file ? file + "\n" : string.Empty);
    }
}
