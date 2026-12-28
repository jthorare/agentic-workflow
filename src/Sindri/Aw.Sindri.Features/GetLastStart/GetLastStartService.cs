using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Setup;

namespace Aw.Sindri.Features.GetLastStart;

/// <summary>Answers the choice <see cref="IStartChoices"/> holds; a missing or unreadable file is an answer with both members null, never an error.</summary>
/// <param name="choices">The last-start file.</param>
/// <param name="catalog">The agent catalog.</param>
/// <param name="checks">Whether an agent is ready.</param>
/// <param name="facts">The repos, as setup counts them.</param>
internal sealed class GetLastStartService(IStartChoices choices, IAgentCatalog catalog, IStartChecks checks, ISetupFacts facts) : IService<GetLastStartRequest, LastStartView>
{
    public async ValueTask<Result<LastStartView>> Handle(GetLastStartRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var last = await choices.Last(cancellationToken).ConfigureAwait(false);
        _ = (catalog, checks, facts);
        return new LastStartView(last.Repo, last.Agent, [], []);
    }
}
