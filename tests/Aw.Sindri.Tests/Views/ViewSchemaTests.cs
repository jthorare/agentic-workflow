using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Tests.Views;

/// <summary>The views schema version: it moves with every fold or row-shape change, and the projector rebuilds the views from the ledger when it differs.</summary>
public sealed class ViewSchemaTests
{
    [Fact, Trait("Lane", "unit")]
    public void Version_is_52() =>
        Assert.Equal(52, ViewSchema.Version);   // the needs-you row's highRisk field (issue 5561); board card replies (views.db 0022); the Home row carries its owner or minion channel (issue 4918 follow-up); the inbox-triage view (views.db 0021, Boards PR 7); the board-bindings view and BoardRow.AutoMove (views.db 0020, issue 5248); the launch row carries the last turn end its skill session needed the owner at (#4966); the board-card-history view, and the board-cards row carries its source, open link conflicts and last reopen (views.db 0019, issue 5247)
}
