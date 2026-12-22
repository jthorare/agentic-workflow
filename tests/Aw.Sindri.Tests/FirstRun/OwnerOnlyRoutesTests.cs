using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Features.ConnectAccount;
using Aw.Sindri.Features.RestartProcess;
using Aw.Sindri.Host;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.ConnectAccount;
using Aw.Sindri.Tests.RestartProcess;
using Aw.Sindri.Tests.SetupSources;

namespace Aw.Sindri.Tests.FirstRun;

/// <summary>RestartProcess and ConnectAccount are the owner's (first-run spec decisions 11 and 13): a caller without the per-start human token, the launched session first, gets SND-AUTH-002, as `profile set` does.</summary>
public sealed class OwnerOnlyRoutesTests
{
    private readonly ConnectAccountRig _accounts = new();

    private SliceHarness Slice => _accounts.Slice;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "unit")]
    public async Task The_owner_with_the_human_token_is_not_refused()
    {
        using var entered = Slice.Callers.Enter(A.Caller().Human().Build());

        var restart = await new RestartProcessService(Slice.Callers, new FixedOpenRuns(), new RecordingStop(), new FixedBuildStamps()).Handle(new RestartProcessRequest(), Token);
        var connect = await Record.ExceptionAsync(async () => await _accounts.Service().Handle(new ConnectAccountRequest("linear"), Token));

        Assert.True(restart.IsSuccess);
        _ = Assert.IsType<NotSupportedException>(connect);   // Linear sign-in is a later slice of the accounts step
    }

    [Fact, Trait("Lane", "unit")]
    public void A_caller_with_the_token_and_no_launch_marker_is_human_and_one_with_a_launch_marker_is_a_session()
    {
        var owner = CallerHeaderParsing.Parse("human", terminal: null, client: null, repo: null, launch: null);
        var launched = CallerHeaderParsing.Parse("human", terminal: null, client: null, repo: null, launch: "LCH-00000000000000000000000000000001");

        Assert.Equal((CallerClass.Human, null), (owner.Value.Class, owner.Value.Launch));   // an agent the owner started, with the token: not refused
        Assert.Equal(CallerClass.Session, launched.Value.Class);
        _ = Assert.NotNull(launched.Value.Launch);
    }
}
