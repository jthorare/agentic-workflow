using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Features.RerunReviewChecks;

/// <summary>
/// Runs the failed checks of one commit of a pull request again, for the owner's press in the app only (issue 2980): a run costs CI minutes, so no agent
/// session and no service asks for it. A refusal of the forge says so in its words.
/// </summary>
/// <param name="callers">The caller.</param>
/// <param name="links">Finds the pull request.</param>
/// <param name="pulls">The forge port.</param>
/// <param name="once">What was just asked.</param>
internal sealed class RerunReviewChecksService(ICallerContextAccessor callers, ReviewPullLinks links, IPullRequests pulls, RerunOnce once)
    : IService<RerunReviewChecksRequest, RerunReviewChecksResponse>
{
    private const string What = "running checks again";

    public async ValueTask<Result<RerunReviewChecksResponse>> Handle(RerunReviewChecksRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Refusal() is { } refused)
        {
            return refused;
        }

        var found = await links.Find(request.Owner, request.Repo, request.Number, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var entry = once.Of(found.Value.Link + "@" + request.Head);
        await entry.Turn.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return entry.Said(once.Now) is { } said ? said : await Ask(entry, found.Value.Link, request.Head, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = entry.Turn.Release();
        }
    }

    private async ValueTask<Result<RerunReviewChecksResponse>> Ask(RerunOnce.Entry entry, string link, string head, CancellationToken cancellationToken)
    {
        // why: the page can be older than GitHub, and checks of a replaced commit say nothing about the pull request
        var now = await pulls.Get(link, cancellationToken).ConfigureAwait(false);
        if (now.IsError)
        {
            return now.Error;
        }

        if (!string.Equals(now.Value.HeadSha, head, StringComparison.OrdinalIgnoreCase))
        {
            return NotRerun("The pull request has newer commits. Press Reload to see their checks.");
        }

        var rerun = await pulls.RerunChecks(link, head, cancellationToken).ConfigureAwait(false);

        // why: GitHub may have taken the request before the answer was lost, so this is no refusal
        if (rerun.IsError && !string.Equals(rerun.Error.Code, SindriErrors.ForgeUnavailable.Code, StringComparison.Ordinal))
        {
            return NotRerun("GitHub refused to run the checks again. " + Words(rerun.Error.Message));
        }

        var answer = rerun.IsError ? new RerunReviewChecksResponse(0, Unsure: true) : new RerunReviewChecksResponse(rerun.Value.Taken) { Refused = rerun.Value.Refused };
        entry.Keep(answer, once.Now);
        return answer;
    }

    private static Error NotRerun(string why) => SindriErrors.ReviewChecksNotRerun.With(why);

    private Error? Refusal() =>
        OwnerCaller.RefusalUnlessOwner(callers, What)
        ?? (callers.Current is { Terminal: true } ? SindriErrors.AuthRefused.With(What + " is for a press in the app") : null);

    // "AW-FORGE-007: Resource not accessible" reads as GitHub's sentence alone.
    private static string Words(string message) =>
        message.StartsWith("AW-", StringComparison.Ordinal) && message.IndexOf(": ", StringComparison.Ordinal) is var at and > 0 ? message[(at + 2)..] : message;
}
