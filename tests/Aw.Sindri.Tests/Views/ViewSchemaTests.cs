using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Tests.Views;

/// <summary>The views schema version: it moves with every fold or row-shape change, and the projector rebuilds the views from the ledger when it differs.</summary>
public sealed class ViewSchemaTests
{
    [Fact, Trait("Lane", "unit")]
    public void Version_is_55() =>
        Assert.Equal(55, ViewSchema.Version);   // the needs-you row's highRisk field (issue 5561); the card row carries notes, priority, due date and labels (#5808)
}
