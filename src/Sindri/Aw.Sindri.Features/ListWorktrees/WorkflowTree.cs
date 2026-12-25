using System.Text.RegularExpressions;

namespace Aw.Sindri.Features.ListWorktrees;

/// <summary>
/// Who a tree nobody recorded belongs to. A workflow step's tree starts on 'wf/&lt;workflow&gt;/&lt;revision&gt;-&lt;occurrence&gt;-&lt;node&gt;/work' ('-&lt;item&gt;' after the node in a 'for_each'),
/// which names one run and one step (issue 6199). For display only: an agent can switch or rename its branch and a person can name one like this, so nothing decides from it whether a tree is removed or counted.
/// </summary>
internal static partial class WorkflowTree
{
    [GeneratedRegex(@"^wf/(?<workflow>[a-z0-9][a-z0-9-]*)/(?<revision>[1-9][0-9]*)-(?<occurrence>[1-9][0-9]*)-(?<step>[a-z][a-z0-9_]*(-[1-9][0-9]*)?)/work\z", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Branch { get; }

    /// <summary>The owner a row shows for the tree on <paramref name="branch"/>.</summary>
    /// <param name="branch">The branch, empty for a detached HEAD.</param>
    /// <returns>'workflow:&lt;run&gt;/&lt;step&gt;' for a step's branch, else empty: the owner is not known.</returns>
    internal static string OwnerOf(string branch) =>
        Branch.Match(branch) is { Success: true } m ? $"workflow:{m.Groups["workflow"].Value}@{m.Groups["revision"].Value}:{m.Groups["occurrence"].Value}/{m.Groups["step"].Value}" : string.Empty;
}
