using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Commands;

/// <summary>Parsed arguments of 'sindri review action' (#4859).</summary>
/// <param name="Pull">The target PR.</param>
/// <param name="Body">The request body for POST /sindri/reviews/{owner}/{repo}/{number}/action.</param>
/// <param name="Json">Print raw JSON.</param>
/// <param name="NoStart">Never start serve when it is down.</param>
internal sealed record ReviewActionArgs(ReviewPullRef Pull, ReviewActionBody Body, bool Json, bool NoStart)
{
    private static readonly HashSet<string> _valueFlags = new(["--head", "--base", "--url"], StringComparer.Ordinal);

    internal static ReviewActionArgs? Parse(string[] args)
    {
        if (ReviewFixArgs.Positional(args) is not { } headArgs || ReviewFixArgs.ReadFlags(args[2..], _valueFlags) is not { } parsed)
        {
            return null;
        }

        if (!parsed.Values.TryGetValue("--head", out var head) || string.IsNullOrWhiteSpace(head)
            || !parsed.Values.TryGetValue("--base", out var @base) || string.IsNullOrWhiteSpace(@base))
        {
            return null;
        }

        var url = parsed.Values.GetValueOrDefault("--url") ?? headArgs.Pr.Url;
        return new ReviewActionArgs(headArgs.Pr.Pull, new ReviewActionBody(headArgs.Second, url, head, @base), parsed.Json, parsed.NoStart);
    }
}
