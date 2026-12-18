using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Tests.Views;

/// <summary>The views schema version: it moves with every fold or row-shape change, and the projector rebuilds the views from the ledger when it differs.</summary>
public sealed class ViewSchemaTests
{
    [Fact, Trait("Lane", "unit")]
    public void Version_is_46() =>
        Assert.Equal(46, ViewSchema.Version);   // the board-bindings view and BoardRow.AutoMove (views.db 0020, issue 5248)
}
