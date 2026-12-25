using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Tests.Views;

/// <summary>The views schema version: it moves with every fold or row-shape change, and the projector rebuilds the views from the ledger when it differs.</summary>
public sealed class ViewSchemaTests
{
    [Fact, Trait("Lane", "unit")]
    public void Version_is_60() =>
        Assert.Equal(60, ViewSchema.Version);   // the launch row keeps when it last started, ended or came back (#6030); 59: the needs-you kind gains agent-back (#6571); 58: the launch row carries the folder the session opened in, so resume starts there (#6425); the launch row's step carries its for_each item (#6368); the needs-you row's highRisk field (issue 5561); it carries a workflow question's choices, whether it takes text and which question it shows (#5869)
}
