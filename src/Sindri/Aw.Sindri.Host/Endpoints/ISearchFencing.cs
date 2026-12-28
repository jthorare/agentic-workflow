using Aw.Sindri.Features.Search;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// Writes what a search found for a session caller with other people's text inside the untrusted fence (issue 6088). A port for the same reason as
/// <see cref="IProjectFencing"/>: the fence lives in the MCP namespace, which already depends on this one (ARCH-CYCLE-001).
/// </summary>
internal interface ISearchFencing
{
    /// <summary>The answer as a session reads it.</summary>
    /// <param name="found">What was found.</param>
    /// <returns>The JSON answer with titles and state names fenced.</returns>
    public IResult Found(SearchResponse found);
}
