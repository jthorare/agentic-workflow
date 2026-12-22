using System.Text.Json;
using Aw.Sindri.Features.LinearIssues;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// Writes a live Linear project for a session caller with its name and description inside the untrusted fence: they are Linear's own text, which the ingest clean never saw. A port for the same
/// reason as <see cref="IProjectFencing"/>: the fence lives in the MCP namespace, which already depends on this one (ARCH-CYCLE-001).
/// </summary>
internal interface ILinearProjectFencing
{
    /// <summary>A live or written project as a session reads it.</summary>
    /// <param name="value">The project.</param>
    /// <returns>The JSON with the name and the description fenced.</returns>
    public JsonElement Project(LinearProjectWriteView value);

    /// <summary>A session's edit with its opened values out of the fence: it read them fenced, and the conflict check compares them with Linear's plain text.</summary>
    /// <param name="body">The edit as the session sent it.</param>
    /// <returns>The edit; an opened value that isn't one whole fence, and every new value, stays as sent.</returns>
    public ChangeLinearProjectBody Opened(ChangeLinearProjectBody body);

    /// <summary>The differing fields of an edit's 409 as a session reads them.</summary>
    /// <param name="fields">The fields.</param>
    /// <returns>The fields, a name's and a description's values fenced.</returns>
    public LinearFieldConflict[] Fields(IReadOnlyList<LinearFieldConflict> fields);
}
