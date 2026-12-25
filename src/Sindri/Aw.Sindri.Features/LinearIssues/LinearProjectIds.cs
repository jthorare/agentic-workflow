using Aw.Context.Core.Sources;
using Aw.Kernel;
using Aw.Sindri.Core;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>The project a Linear project route names.</summary>
internal static class LinearProjectIds
{
    /// <summary>Reads the route's project.</summary>
    /// <param name="asked">The route's text.</param>
    /// <returns>The id, or SND-CLI-003.</returns>
    internal static Result<ExternalId> Parse(string asked) => ExternalId.TryFrom(asked, out var id)
        ? id
        : SindriErrors.InvalidInput.With("the project is its Linear id, or the id at the end of its url");
}
