using System.Globalization;
using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Host.Commands;

/// <summary>'board card wake --together' (<see cref="CardWakeVerbs"/>, continued; issue 7063): the button of the line about agents that ended together.</summary>
internal sealed partial class CardWakeVerbs
{
    private const string NothingLeft = "nothing was started: these agents were asked before, or their cards changed\n";

    private async Task<int> Together(BoardCardArgs parsed, CancellationToken ct)
    {
        var read = await client.GetView<GetEndedAgentsResponse>("/sindri/agents/ended-together", ct).ConfigureAwait(false);
        if (read.IsError)
        {
            return await output.Error(read.Error).ConfigureAwait(false);
        }

        var line = read.Value.Value;
        if (line.At is not { } at || line.Cards.Count == 0)
        {
            return parsed.Has("--json")
                ? await output.Raw("""{"cards":[]}"""u8.ToArray(), 0).ConfigureAwait(false)
                : await output.Text(Standing(line) + Others(line), 0).ConfigureAwait(false);
        }

        var back = await client.Post<BringAgentsBackRequest, BringAgentsBackResponse>(
            "/sindri/agents/bring-back",
            new BringAgentsBackRequest(at),
            ct).ConfigureAwait(false);
        if (back.IsError)
        {
            return await output.Error(back.Error).ConfigureAwait(false);
        }

        return parsed.Has("--json")
            ? await output.Raw(back.Value.Body, 0).ConfigureAwait(false)
            : await output.Text(Asked(back.Value.Value.Cards.Count) + Others(line), 0).ConfigureAwait(false);
    }

    private static string Asked(int agents) => agents == 0 ? NothingLeft
        : string.Create(CultureInfo.InvariantCulture,
            $"asked {agents} {(agents == 1 ? "agent" : "agents")} to come back, a few at a time; run it again to see how many are back\n");

    // how far an earlier press is
    private static string Standing(GetEndedAgentsResponse line)
    {
        var asked = line.Coming + line.Back + line.Failed.Count;
        return asked == 0 ? "no agents to bring back\n"
            : string.Create(CultureInfo.InvariantCulture,
                $"{line.Back} of {asked} are back, {line.Coming} still to come, {line.Failed.Count} did not come back\n")
                + string.Concat(line.Failed.Select(static f => f + "\n"));
    }

    private static string Others(GetEndedAgentsResponse line) => line.Staying.Count == 0 ? string.Empty : $"the others: {string.Join(", ", line.Staying)}\n";
}
