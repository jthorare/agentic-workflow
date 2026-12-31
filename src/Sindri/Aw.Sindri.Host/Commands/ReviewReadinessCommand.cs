using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Features.GetReviewReadiness;
using Aw.Sindri.Host.Text;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri review readiness &lt;link&gt; [--json]' (issue 5222, PR 2): the one readiness decision for a pull request, in process. It reads
/// the forge (the strict reading and the changed files) and the local records, appends the decision to the private record once per input,
/// and never starts or calls the control plane. Nothing acts on the decision. Exit 0 ready, 1 held, 2 a forge or tool error.
/// </summary>
internal static class ReviewReadinessCommand
{
    /// <summary>The command's form, for its errors.</summary>
    internal const string Usage = "review readiness <link> [--json]";

    /// <summary>Runs the read.</summary>
    /// <param name="args">The words after 'review readiness'.</param>
    /// <param name="services">The scoped container.</param>
    /// <param name="output">Where the answer goes.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The exit code.</returns>
    internal static async Task<int> Run(string[] args, IServiceProvider services, Output output, CancellationToken ct)
    {
        var (link, json) = args switch
        {
            [var l] when !l.StartsWith('-') => (l, false),
            [var l, "--json"] when !l.StartsWith('-') => (l, true),
            ["--json", var l] when !l.StartsWith('-') => (l, true),
            _ => (null, false),
        };
        if (link is null)
        {
            return await output.Error(SindriErrors.InvalidInput.With($"'review readiness {string.Join(' ', args)}' isn't a readiness command: {Usage}")).ConfigureAwait(false);
        }

        var answer = await services.GetRequiredService<IService<GetReviewReadinessRequest, GetReviewReadinessResponse>>().Handle(new GetReviewReadinessRequest(link), ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            _ = await output.Error(answer.Error).ConfigureAwait(false);
            return 2;
        }

        var exit = answer.Value.Decision.Ready ? 0 : 1;
        return json ? await output.Json(answer.Value, exit).ConfigureAwait(false) : await output.Text(ReadinessText.Answer(link, answer.Value), exit).ConfigureAwait(false);
    }
}
