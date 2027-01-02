using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Keeps one message for each card whose agent ended with the others; the delivery pass brings the agents back a few at a time (<see cref="TogetherPace"/>) and types it in.
/// The message's id comes from the launch that ended, so a second press sends nothing.
/// </summary>
[AwCommand]
internal sealed class BringAgentsBackService(
    EndedAgentCards cards,
    ICardWakes wakes,
    ICallerContextAccessor callers) : IService<BringAgentsBackRequest, BringAgentsBackResponse>
{
    public async ValueTask<Result<BringAgentsBackResponse>> Handle(BringAgentsBackRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is not { } caller || !OwnerCaller.IsPerson(caller))
        {
            return SindriErrors.AuthRefused.With("Only a person brings back agents that ended together; nothing was started");
        }

        var read = await cards.Read(cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var group = read.Value.FirstOrDefault(g => g.Ended.At == request.At);
        if (group is null)
        {
            return new BringAgentsBackResponse([]);
        }

        var text = Text(group.Ended);
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        foreach (var agent in group.Can)
        {
            // why: only an agent with a card can come back
            var kept = await wakes.Add(
                new NewCardWake(agent.Card!.Id, EndedAgentCards.Request(agent.Launch.Id), hash, text, TogetherPace.Source)
                {
                    Actor = caller.Actor,
                    Launch = agent.Launch.Id.Value,
                },
                cancellationToken).ConfigureAwait(false);
            if (kept.IsError)
            {
                return kept.Error;
            }
        }

        return new BringAgentsBackResponse(group.Cards);
    }

    private static string Text(AgentsEndedTogether ended)
    {
        var others = ended.Launches.Count - 1;
        var noun = ended.Launches.Count == 2 ? "agent" : "agents";
        var why = ended.Closed ? "because your terminals were closed" : "because your terminals were gone";
        var advice = "so look at the state of your work before you go on with it.";
        return string.Create(
            CultureInfo.InvariantCulture,
            $"You and {others} other {noun} ended at {ended.At.UtcDateTime:yyyy-MM-dd HH:mm} UTC {why}, {advice}");
    }
}
