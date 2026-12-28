using Aw.Sindri.Features.GetSession;
using Aw.Sindri.Features.ListSessions;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// Writes a session answer for a fenced caller with the titles inside the untrusted fence, as the board routes do. A port for the reason
/// <see cref="IProjectFencing"/> is one: the fence lives in the MCP namespace, which already depends on this one (ARCH-CYCLE-001).
/// </summary>
internal interface ISessionFencing
{
    /// <summary>The list as a fenced caller reads it.</summary>
    /// <param name="list">The list.</param>
    /// <returns>The JSON answer with the titles fenced.</returns>
    public IResult List(SessionList list);

    /// <summary>One session as a fenced caller reads it.</summary>
    /// <param name="view">The session.</param>
    /// <returns>The JSON answer with the title fenced.</returns>
    public IResult One(SessionView view);
}
