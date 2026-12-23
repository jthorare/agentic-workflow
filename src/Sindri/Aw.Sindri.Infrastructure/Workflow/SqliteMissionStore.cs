using Aw.Kernel;
using Aw.Kernel.Data;
using Aw.Kernel.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Missions;
using Aw.Sindri.Infrastructure.Ledger;

namespace Aw.Sindri.Infrastructure.Workflow;

internal sealed class SqliteMissionStore(LedgerDatabase database, IIdGenerator ids) : IMissionStore
{
    private const int DefaultCap = 2;

    public ValueTask<Result<MissionId>> Add(string repo, MissionPlan plan, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var mission = MissionId.New(ids);
        var id = mission.Value;
        return RecipeSessions.Write<MissionId>(
            database,
            async (session, ct) =>
            {
                foreach (var statement in Statements(id, repo, plan))
                {
                    var written = await RecipeSessions.Execute(session, statement, ct).ConfigureAwait(false);
                    if (written.IsError)
                    {
                        return written.Error;
                    }
                }

                return mission;
            },
            cancellationToken);
    }

    private static IEnumerable<SqlStatement> Statements(string id, string repo, MissionPlan plan)
    {
        yield return new SqlStatement(
            "INSERT INTO missions(mission_id,repo,goal,cap,state,current_revision,decisions_json) VALUES ($id,$repo,$goal,$cap,'planning',1,$decisions)",
            c =>
            {
                _ = c.Bind("$id", id);
                _ = c.Bind("$repo", repo);
                _ = c.Bind("$goal", plan.Goal);
                _ = c.Bind("$cap", DefaultCap);
                _ = c.Bind("$decisions", plan.DecisionsJson);
            });
        yield return new SqlStatement(
            "INSERT INTO mission_revisions(mission_id,revision,tasks_json,hash) VALUES ($id,1,$tasks,$hash)",
            c =>
            {
                _ = c.Bind("$id", id);
                _ = c.Bind("$tasks", plan.TasksJson);
                _ = c.Bind("$hash", plan.TasksHash);
            });
        foreach (var stage in plan.Stages)
        {
            yield return new SqlStatement(
                "INSERT INTO mission_cards(mission_id,revision,stage_id,attempt,state,merge_suggest,card_text) VALUES ($id,1,$stage,1,'waiting',$suggest,$text)",
                c =>
                {
                    _ = c.Bind("$id", id);
                    _ = c.Bind("$stage", stage.Id.Value);
                    _ = c.Bind("$suggest", stage.MergeSuggest);
                    _ = c.Bind("$text", stage.CardText);
                });
        }
    }
}
