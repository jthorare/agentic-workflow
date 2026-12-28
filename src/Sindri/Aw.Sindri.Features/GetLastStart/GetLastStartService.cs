using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.GetLastStart;

/// <summary>Answers the choice <see cref="IStartChoices"/> holds; a missing or unreadable file is an answer with both members null, never an error.</summary>
/// <param name="choices">The last-start file.</param>
/// <param name="picker">The agents this computer may use.</param>
internal sealed class GetLastStartService(IStartChoices choices, AgentPicker picker) : IService<GetLastStartRequest, LastStartView>
{
    public async ValueTask<Result<LastStartView>> Handle(GetLastStartRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var usable = await picker.Usable(AgentOrder.Agents, cancellationToken).ConfigureAwait(false);
        if (usable.IsError)
        {
            return usable.Error;
        }

        var first = await picker.First(cancellationToken).ConfigureAwait(false);
        var agents = usable.Value.OrderByDescending(a => first.IsSuccess && a == first.Value.Agent).Select(static a => a.Value).ToList();
        var last = await choices.Last(cancellationToken).ConfigureAwait(false);
        return new LastStartView(last.Repo, last.Agent is { } agent && agents.Contains(agent, StringComparer.Ordinal) ? agent : null) { Agents = agents };
    }
}
