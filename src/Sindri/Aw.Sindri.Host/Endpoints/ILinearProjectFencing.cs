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

    /// <summary>
    /// An edit with its values out of the fence: a fenced caller read them fenced. The opened ones are compared with Linear's plain text, and the new ones are what Linear gets, so an unchanged value
    /// sent back neither conflicts nor writes the marking.
    /// </summary>
    /// <param name="body">The edit as the caller sent it.</param>
    /// <returns>The edit, or null when a new value holds the marking and isn't one whole fence, so there is no text to write.</returns>
    public ChangeLinearProjectBody? Unfenced(ChangeLinearProjectBody body);

    /// <summary>A new project with its name and description out of the fence, as <see cref="Unfenced(ChangeLinearProjectBody)"/> does for an edit.</summary>
    /// <param name="request">The request as the caller sent it.</param>
    /// <returns>The request, or null when a text holds the marking and isn't one whole fence.</returns>
    public CreateLinearProjectRequest? Unfenced(CreateLinearProjectRequest request);

    /// <summary>The differing fields of an edit's 409 as a session reads them.</summary>
    /// <param name="fields">The fields.</param>
    /// <returns>The fields, a name's and a description's values fenced.</returns>
    public LinearFieldConflict[] Fields(IReadOnlyList<LinearFieldConflict> fields);
}
