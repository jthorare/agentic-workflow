using Aw.Kernel;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.OpenTargets;

namespace Aw.Sindri.Core.NeedsYou;

public static partial class NeedsYouRows
{
    /// <summary>The row of a lost agent that reports again (issue 6385): the one command that brings it back.</summary>
    /// <param name="back">The fact.</param>
    /// <param name="since">When it was recorded.</param>
    /// <returns>The row.</returns>
    public static Result<NeedsYouRow> ForAgentBack(LaunchReturned back, DateTimeOffset since)
    {
        ArgumentNullException.ThrowIfNull(back);
        var cli = CliForm.Parse("sindri agents revive <launch>").Bind(form => form.Fill("launch", back.Launch));
        if (cli.IsError)
        {
            return cli.Error;
        }

        var id = NeedsYouRowIds.AgentBack(back.Launch);
        return new NeedsYouRow(
            id,
            NeedsYouKind.Park,
            "agent · back",
            new NeedsYouSubject(SubjectKind.Item, SubjectId.From(back.Item.Value)),
            back.Item,
            "A lost agent is still running",
            "Sindri stopped hearing from it and now hears it again. It stays ended until you bring it back with: " + cli.Value.Text,
            Repo: null,
            Urgency.Colour,
            since,
            RecordedOnly: false,
            Notice: null,
            AnswerKind: null,
            PrimaryAction: null,
            [],
            cli.Value.Text,
            new NeedsYouOpen(NeedsYouRoutes.Row(id), "Show"));
    }
}
