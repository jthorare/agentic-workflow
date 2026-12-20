using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Features.RunReviewAction;

/// <summary>
/// Runs a custom shell action of the review bar (#5525 R3). Only the human may: the command is a shell script, and a session's own sandbox is the place for its commands. The PR's values are
/// quoted into the script by <see cref="ReviewActionScript"/>, the shell runs for at most 60 s, and a non-zero exit is part of the answer.
/// </summary>
/// <param name="callers">The caller.</param>
/// <param name="runner">Runs the script.</param>
internal sealed class RunReviewActionService(ICallerContextAccessor callers, IReviewActionRunner runner) : IService<RunReviewActionRequest, RunReviewActionResponse>
{
    internal const int OutputTail = 4000;
    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    public async ValueTask<Result<RunReviewActionResponse>> Handle(RunReviewActionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is not { Class: CallerClass.Human })
        {
            return SindriErrors.AuthRefused.With("running a review action is the human's: it runs a shell script on this machine");
        }

        var script = ReviewActionScript.Build(request.Command, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["url"] = request.Url,
            ["number"] = request.Number.ToString(CultureInfo.InvariantCulture),
            ["repo"] = $"{request.Owner}/{request.Repo}",
            ["head"] = request.Head,
            ["base"] = request.Base,
        });
        var run = await runner.Run(script, Timeout, cancellationToken).ConfigureAwait(false);
        var ran = run.End == ReviewActionEnd.Exited;
        return new RunReviewActionResponse(ran, ran ? run.ExitCode : -1, run.End == ReviewActionEnd.TimedOut, Tail(run.Output));
    }

    private static string Tail(string output) => output.Length <= OutputTail ? output : output[^OutputTail..];
}
