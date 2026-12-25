using Aw.Sindri.Core.Commands;
using Aw.Sindri.Features.FocusSession;
using Aw.Sindri.Features.StopSession;
using Aw.Sindri.Host.Catalog;

namespace Aw.Sindri.Tests.ListCommands;

/// <summary>The catalog and the session routes (collector spec CA-7, #3023): FocusSession is a ready desk row, the owner's only; the queries get none.</summary>
public sealed class SessionCatalogTests
{
    private static IReadOnlyList<CommandRow> Rows => new CommandCatalog().Rows;

    [Fact, Trait("Lane", "unit")]
    public void Catalog_lists_FocusSession_as_a_ready_desk_row_for_the_owner_only()
    {
        var focus = Assert.Single(Rows, r => r.Action.Value == "FocusSession");

        Assert.Equal((ActionClass.Desk, "ready", "POST", "/sindri/sessions/{provider}/{id}/focus", false, false), (focus.Class, focus.Ui, focus.Method, focus.Route, focus.NeedsTerminal, focus.Destructive));
        Assert.Equal(typeof(FocusSessionRequest), focus.CommandType);
        Assert.Equal("sindri agents focus <ref>", focus.Cli.Text);
        Assert.True(focus.OwnerOnly);
    }

    [Fact, Trait("Lane", "unit")]
    public void Catalog_lists_StopSession_as_a_destructive_row_for_the_owner_only()
    {
        var stop = Assert.Single(Rows, r => r.Action.Value == "StopSession");

        Assert.Equal((ActionClass.Desk, "ready", "/sindri/sessions/{provider}/{id}/stop", true, true), (stop.Class, stop.Ui, stop.Route, stop.Destructive, stop.OwnerOnly));
        Assert.Equal(typeof(StopSessionRequest), stop.CommandType);
    }

    [Fact, Trait("Lane", "unit")]
    public void Catalog_has_no_row_for_the_two_session_queries() =>
        Assert.DoesNotContain(Rows, r => new[] { "ListSessions", "GetSession", "GetSessionPreview" }.Contains(r.Action.Value, StringComparer.Ordinal));
}
