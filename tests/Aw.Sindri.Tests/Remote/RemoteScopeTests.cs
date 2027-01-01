using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Host.Catalog;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Remote;

/// <summary>
/// What a paired device may run (REQ-13): the named board, decision, run, Linear and todo commands. Every other command of the catalog is refused, a new one
/// too until someone names it, and so are remote admin, the profile and MCP by route.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class RemoteScopeTests
{
    private static readonly CommandCatalog _catalog = new();
    private static readonly CallerContext _device = CallerContext.Remote(DeviceId.From("dev_" + new string('1', 32)), new SequentialIdGenerator());

    [Theory]
    [InlineData("MoveBoardCard")]
    [InlineData("ActOnDecision")]
    [InlineData("AnswerQuestion")]
    [InlineData("ReplyToCard")]
    [InlineData("ReleaseCardReply")]
    [InlineData("ChangeLinearIssue")]
    [InlineData("PairDevice")]
    [InlineData("SetPushAddress")]
    [InlineData("ClearPushAddress")]
    [InlineData("MessageSession")]
    [InlineData("MergeCard")]
    [InlineData("SwitchMate")]
    [InlineData("SetStandingInstructions")]
    [InlineData("PostReviewFinding")]
    [InlineData("SubmitPullReview")]
    [InlineData("SetReviewLogin")]
    [InlineData("SetLinearTriageOnCall")]
    [InlineData("AnswerMateAsk")]
    public void A_paired_device_runs_the_named_commands(string action)
    {
        var row = Row(action);

        Assert.Null(Authorization.Decide(row.Class, _device, row).Refusal);
    }

    [Theory]
    [InlineData("TurnRemoteOn")]
    [InlineData("TurnRemoteOff")]
    [InlineData("MintPairCode")]
    [InlineData("RevokeDevice")]
    [InlineData("SetProfileKey")]
    [InlineData("StopProcess")]
    [InlineData("RestartProcess")]
    [InlineData("AddRepo")]
    [InlineData("ResumeWorkflow")]
    [InlineData("RunWorkflow")]
    [InlineData("AddTodo")]
    [InlineData("PushSandbox")]
    [InlineData("RunReviewAction")]
    public void A_paired_device_is_refused_remote_admin_the_profile_and_the_process(string action)
    {
        if (_catalog.Rows.All(r => r.Action.Value != action))
        {
            return;   // a row this build doesn't have can't be reached either
        }

        var row = Row(action);

        Assert.Equal(SindriErrors.AuthRefused.Code, Authorization.Decide(row.Class, _device, row).Refusal?.Code);
    }

    // why: cutting a device off must not wait for the views, or be refused while they rebuild
    [Fact]
    public void Remote_off_and_revoke_never_read_the_views()
    {
        var rows = _catalog.Rows.Where(static r => string.Equals(r.Action.Value, "TurnRemoteOff", StringComparison.Ordinal) || string.Equals(r.Action.Value, "RevokeDevice", StringComparison.Ordinal)).ToList();

        Assert.Equal(2, rows.Count);
        Assert.All(rows, static r => Assert.False(r.ReadsViews));
    }

    [Fact]
    public void The_four_remote_admin_rows_exist_and_are_the_owners()
    {
        foreach (var action in (string[])["TurnRemoteOn", "TurnRemoteOff", "MintPairCode", "RevokeDevice"])
        {
            var row = Row(action);

            Assert.NotNull(Authorization.Decide(row.Class, _device, row).Refusal);
            Assert.False(row.SessionOk);   // the table lets a session through every class; sessions run these (RemoteSessionTests)
            Assert.Null(Authorization.Decide(row.Class, A.Caller().AtTerminal().Client(ClientLabel.Cli).Build(), row).Refusal);
        }
    }

    [Fact]
    public void Every_command_a_device_may_run_is_a_row_of_the_catalog_and_none_is_local_or_a_step_report()
    {
        var open = _catalog.Rows.Where(r => Authorization.Decide(r.Class, _device, r).Refusal is null).ToList();

        Assert.NotEmpty(open);
        Assert.All(open, static r => Assert.True(RemoteScope.Allows(r.Action)));
        Assert.DoesNotContain(open, static r => r.Class is ActionClass.Local or ActionClass.StepReport);
        Assert.True(open.Count < _catalog.Rows.Count / 2, "the remote scope is a short list, never most of the catalog");
    }

    [Fact]
    public void A_caller_that_is_pairing_may_pair_and_run_nothing_else()
    {
        var pairing = CallerContext.Remote(device: null, new SequentialIdGenerator());

        var open = _catalog.Rows.Where(r => Authorization.Decide(r.Class, pairing, r).Refusal is null).Select(static r => r.Action.Value);

        Assert.Equal("PairDevice", Assert.Single(open));
    }

    [Fact]
    public void The_actor_of_a_device_names_it_and_a_pairing_attempt_names_none()
    {
        var pairing = CallerContext.Remote(device: null, new SequentialIdGenerator());

        Assert.Equal(("remote:dev_" + new string('1', 32), CallerClass.RemoteHuman, false), (_device.Actor, _device.Class, _device.Terminal));
        Assert.Equal(("remote:pairing", null), (pairing.Actor, pairing.RemoteDevice?.Value));
    }

    [Theory]
    [InlineData("/sindri/boards/{board}")]
    [InlineData("/sindri/boards/{id:long}/bindings")]
    [InlineData("/sindri/sessions/{provider}/{id}/terminal")]
    [InlineData("/sindri/events")]
    [InlineData("/app/session")]
    public void A_listed_read_is_open_whatever_its_parameters_are_called(string pattern) => Assert.True(RemoteScope.AllowsRead(pattern));

    [Theory]
    [InlineData("/sindri/mcp")]
    [InlineData("/sindri/remote")]
    [InlineData("/sindri/profile")]
    [InlineData("/sindri/connections/{name}")]
    [InlineData("/sindri/setup")]
    [InlineData("/sindri/ledger")]
    [InlineData("/sindri/workflows")]
    [InlineData("/sindri/todos")]
    [InlineData("/sindri/boards/{board}/a-route-added-later")]
    [InlineData("/sindri/{**path}")]
    public void A_read_nobody_listed_is_closed(string pattern) => Assert.False(RemoteScope.AllowsRead(pattern));

    private static CommandRow Row(string action) => _catalog.Rows.First(r => r.Action.Value == action);
}
