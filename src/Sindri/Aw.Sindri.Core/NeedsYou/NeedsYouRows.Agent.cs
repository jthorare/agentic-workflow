using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.OpenTargets;

namespace Aw.Sindri.Core.NeedsYou;

public static partial class NeedsYouRows
{
    /// <summary>The row of a lost agent that reports again (issue 6385): which agent, that it still runs, until when, and the one action that brings it back.</summary>
    /// <param name="back">The fact.</param>
    /// <param name="since">When it was recorded.</param>
    /// <param name="repo">The repo of its item, or null.</param>
    /// <returns>The row.</returns>
    public static Result<NeedsYouRow> ForAgentBack(LaunchReturned back, DateTimeOffset since, RepoName? repo)
    {
        ArgumentNullException.ThrowIfNull(back);
        var cli = CliForm.Parse("sindri agents revive <launch>").Bind(form => form.Fill("launch", back.Launch));
        if (cli.IsError)
        {
            return cli.Error;
        }

        var id = NeedsYouRowIds.AgentBack(back.Launch);
        var revive = ActionId.From("ReviveSession");
        var agent = back.Agent is { } named ? $"A lost {named.Value} agent" : "A lost agent";
        var until = back.Until is { } last ? "by " + last.ToString("HH:mm", CultureInfo.InvariantCulture) : "within 30 minutes of its loss";
        // why: a clock time and not "7 min ago": the list's tag never moves with the clock, so a served age would go stale
        var lost = back.Until is { } end ? "lost at " + (end - LaunchRules.Lease).ToString("HH:mm", CultureInfo.InvariantCulture) : "lost and heard again";
        return new NeedsYouRow(
            id,
            NeedsYouKind.AgentBack,
            lost,
            new NeedsYouSubject(SubjectKind.Item, SubjectId.From(back.Item.Value)),
            back.Item,
            $"{agent} still runs: bring it back {until}",
            $"Sindri stopped hearing from it and now hears it again. It stays ended unless you bring it back {until}.",
            repo,
            Urgency.Colour,
            since,
            RecordedOnly: false,
            Notice: null,
            AnswerKind: null,
            PrimaryAction: revive,
            [revive],
            cli.Value.Text,
            new NeedsYouOpen(NeedsYouRoutes.Row(id), "Show"));
    }
}
