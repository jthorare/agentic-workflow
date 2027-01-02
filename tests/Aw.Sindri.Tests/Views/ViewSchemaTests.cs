using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Tests.Views;

/// <summary>The views schema version: it moves with every fold or row-shape change, and the projector rebuilds the views from the ledger when it differs.</summary>
public sealed class ViewSchemaTests
{
    [Fact, Trait("Lane", "unit")]
    public void Version_is_75() =>
        Assert.Equal(75, ViewSchema.Version);   // a card row holds its proof policy, its proof summary the accepted pictures, and a needs-you row what was observed; 74: a board row takes the columns a settings change names; 73: a board binding row says when its column's workflow runs; 72: board proof settings and card proof summaries; 71: a board binding row holds the column's scoped memory names and fact limit; 70: a board row holds how many agents of its cards may run at a time; 69: the launch row names the launch a provider handover took over from (#6774); 68: a column's skill rule holds outcomeRoutes and a skill's report gains findings, clean, ready and merged (#6774); 67: a board binding row holds how often a card may enter its column on its own, and the needs-you kind gains card-stopped; 66: a column's skill in a board binding row holds fixed arguments (#6774); 65: a board binding row holds a column's guidance and workflows (#6858); 64: the needs-you kind gains agent-asks and its subject gains card (#6878); 63: the board-cards row holds where the card stands in its column's skills (#6774); 62: the board-cards row carries the agent chosen for the card (#6916); 61: the binding row carries the skills of a column (#6774); 60: the launch row names the launch a wake continued (#6752); 59: the needs-you kind gains agent-back (#6571); 58: the launch row carries the folder the session opened in, so resume starts there (#6425); the launch row's step carries its for_each item (#6368); the needs-you row's highRisk field (issue 5561); it carries a workflow question's choices, whether it takes text and which question it shows (#5869)
}
