using Aw.Kernel;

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

    private readonly ControlPlaneClient _client = client;
    private readonly Output _output = output;
    private readonly Func<bool, CancellationToken, Task<Error?>> _ensureRunning = ensureRunning;

    internal Task<int> Fix(string[] args, CancellationToken ct) =>
        throw new NotSupportedException($"red stub ({_client.GetType().Name}, {_output.GetType().Name}, {_ensureRunning.Method.Name}, {args.Length}, {ct.CanBeCanceled})");

    internal Task<int> Action(string[] args, CancellationToken ct) =>
        throw new NotSupportedException($"red stub ({_client.GetType().Name}, {_output.GetType().Name}, {_ensureRunning.Method.Name}, {args.Length}, {ct.CanBeCanceled})");
}
