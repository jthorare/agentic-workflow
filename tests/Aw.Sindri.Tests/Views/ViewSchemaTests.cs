using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Tests.Views;

/// <summary>The views schema version: it moves with every fold or row-shape change, and the projector rebuilds the views from the ledger when it differs.</summary>
public sealed class ViewSchemaTests
{
    [Fact, Trait("Lane", "unit")]
    public void Version_is_54() =>
        Assert.Equal(54, ViewSchema.Version);   // the needs-you row's highRisk field (issue 5561); BoardAssignee's namespace is part of the row-shape hash (#5799)
}
