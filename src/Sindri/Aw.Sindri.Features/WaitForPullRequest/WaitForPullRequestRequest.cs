using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.WaitForPullRequest;

/// <summary>Wait for a pull request (MCP pr_wait; #5511 PR 1): blocks until its checks finish, it merges or closes, or it needs attention, so an agent never writes a 'sleep' loop.</summary>
/// <param name="Pr">'owner/name#42' or the pull request's link.</param>
/// <param name="Until">What to wait for: checks_pass, checks_done, merged, closed or attention; null is checks_done.</param>
/// <param name="TimeoutSeconds">How long this one call blocks, 1 to 600; null is 300. A call that times out answers timedOut and the agent asks again.</param>
/// <param name="IntervalSeconds">Seconds between two reads of the forge, 5 to 120; null is 20.</param>
internal sealed record WaitForPullRequestRequest(string Pr, string? Until = null, int? TimeoutSeconds = null, int? IntervalSeconds = null) : IQuery<WaitForPullRequestResponse>;
