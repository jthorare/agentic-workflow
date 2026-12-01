using Aw.Context.Core.Engine;

namespace Aw.Context.Core.Extract;

/// <summary>
/// Finds the Effect services a repo defines and the files that use them (scoping spec 5.1 item 2, issue 2983). A file that defines a service ('Context.Service',
/// 'Context.Tag', 'Context.GenericTag', an 'Effect.Service' class) provides a thing 'thing:service/&lt;id&gt;'; a file that yields or pipes an imported tag uses it. A call shape, not a type fact: regexes over text with comments removed and string contents blanked.
/// </summary>
public static class EffectServicePass
{
    /// <summary>Runs the pass over the files.</summary>
    /// <param name="repo">The repo (its name joins the evidence keys).</param>
    /// <param name="files">The files at the commit.</param>
    /// <returns>The service things, the code files that provide or use them and the edges, ordered.</returns>
    public static ExtractedMap Run(ContextRepoName repo, IReadOnlyList<RepoFile> files) => throw new NotSupportedException();
}
