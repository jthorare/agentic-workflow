using Aw.Kernel;
using Aw.Sindri.Contracts;
using Aw.Sindri.Contracts.Routes;

namespace Aw.Sindri.Ui.Api;

/// <summary>The skills read (<see cref="SindriApiClient"/>, continued).</summary>
internal sealed partial class SindriApiClient
{
    /// <summary>The path of GET /sindri/skills.</summary>
    internal const string SkillsPath = SindriRoutes.Skills;

    /// <inheritdoc />
    public Task<Result<SkillsView>> Skills(Uri api, CancellationToken cancellationToken) =>
        Get<SkillsView>(api, SkillsPath, cancellationToken);
}
