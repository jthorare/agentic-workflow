using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Host.Mcp;

namespace Aw.Sindri.Tests.LedgerFencing;

/// <summary>
/// The ledger read hands out every payload whole, so each event type is on exactly one of two lists: FencePlan.LedgerText (its payload can hold outside text) or the one here.
/// A new event type fails until it is put on one.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class LedgerFencePlanTests
{
    // ids, keys, enums, counts, hashes, versions and dates only
    private const string Ids = """
        board.archived board.assignee.set board.assignee.synced board.binding.state.set board.card.archive.set board.card.flags.set board.card.removed board.card.reply.reconciled
        board.card.reply.rejected board.card.reply.requested board.settings.updated catchup.capped codeindex.built connection.polled connection.removed connection.sign-in-requested
        connection.signed-in context.model.called gateway.token.minted home.act.landed home.act.sent home.cursor.moved home.row.cleared home.row.done home.row.muted home.row.raised
        home.row.revived home.row.seen home.row.snoozed home.row.woke item.open-requested job.cancelled job.resumed job.started job.waiting launch.probed launch.session-reported
        launch.takeover-opened launch.viewer-attached launch.waiting linear.comment.posted linear.issue.changed linear.issue.created linear.project.changed linear.project.created
        linear.project.update.posted memory.facts.forgotten messages.synced model.picking process.started process.stopped project.detached project.hidden review.login-set
        sandbox.learn-ended sandbox.limit-hit scoping.approved scoping.escape service.heartbeat service.paused service.resumed session.ended session.linked session.unlinked
        session.usage setup.consent.given setup.first_workflow.created setup.step.changed triage.reopened views.rebuilt workflow.activated workflow.archived workflow.created
        workflow.node.finished workflow.node.handed-back workflow.node.started workflow.node.taken-over workflow.notes.cleared workflow.paused workflow.revised workflow.run.started
        """;

    // the owner's own settings and typed names (profile, boards, bindings, pins, pages, context maps, recipes, repos)
    private const string Owners = """
        board.binding.saved board.card.moved context.map.built context.map.held context.map.hold.dropped context.map.imported context.map.promoted context.map.proposed
        context.map.published context.map.refreshed context.map.reviewed context.page.written context.pin.written context.sources.synced fleet.changed mcp.registered
        profile.approvals.removed profile.approved profile.checked recipe.approved recipe.registered recipe.registration.completed recipe.revoked repo.added repo.onboarded
        sandbox.allowed
        """;

    // git refs, file paths, PR refs and links; and Sindri's own codes and words
    private const string Refs = """
        agent.op board.binding.dispatched board.card.pr.bound board.pr.closed board.pr.observed collision.detected command.handled item.linked rex.focus.attempted rex.wall.synced
        sandbox.denied worktree.pr.bound worktree.released worktree.tracked
        """;

    private static readonly string[] _noOutsideText = [.. new[] { Ids, Owners, Refs }.SelectMany(static list => list.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))];

    [Fact]
    public void Every_event_type_is_on_exactly_one_list()
    {
        string[] listed = [.. FencePlan.LedgerText.Keys, .. _noOutsideText];
        var all = EventCatalog.All.Select(static e => e.Type).ToList();

        Assert.Empty(all.Except(listed, StringComparer.Ordinal));
        Assert.Empty(listed.Except(all, StringComparer.Ordinal));
        Assert.Empty(listed.GroupBy(static t => t, StringComparer.Ordinal).Where(static g => g.Count() > 1).Select(static g => g.Key));
    }
}
