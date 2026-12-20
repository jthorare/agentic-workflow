using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Features.LinearConnection;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.LinearConnection;

/// <summary>GET /sindri/linear/connection (Linear hub spec 2026-11-04 §3, Settings, Connections, Linear): owner only, at the keyboard or on a paired device.</summary>
[Lane(TestLane.Unit)]
public sealed class GetLinearConnectionServiceTests
{
    private readonly SliceHarness _slice = new();
    private readonly FakeLinearConnectionFacts _facts = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private GetLinearConnectionService Service() => new(_facts, _slice.Callers);

    [Fact]
    public async Task A_session_is_refused_SND_AUTH_002_and_nothing_is_read()
    {
        using var entered = _slice.Callers.Enter(A.Caller().Build());

        var result = await Service().Handle(new GetLinearConnectionRequest(), Token);

        Assert.True(result.IsError);
        Expect.Equal(SindriErrors.AuthRefused.Code, result.Error.Code);
        Expect.Equal(LinearConnectionRules.ReadRefusal, result.Error.Message);
        Expect.Equal(0, _facts.Reads);
    }

    [Fact]
    public async Task The_owner_gets_the_facts_as_they_are()
    {
        using var entered = _slice.Callers.Enter(A.Caller().Human().Build());
        var view = new LinearConnectionView(new LinearKeyStateView("resolves", DateTimeOffset.UnixEpoch), new LinearKeyStateView("notSet", CheckedAt: null), [new LinearConnectionTeamView("t1", "ENG", "Engineering")]);
        _ = _facts.Answering(view);

        var result = await Service().Handle(new GetLinearConnectionRequest(), Token);

        Assert.True(result.IsSuccess);
        Assert.Equal(view, result.Value);
    }

    [Fact]
    public async Task A_paired_device_reads_it_and_a_caller_that_is_still_pairing_does_not()
    {
        var ids = new SequentialIdGenerator();
        using (_slice.Callers.Enter(CallerContext.Remote(device: null, ids)))
        {
            Assert.Equal(SindriErrors.AuthRefused.Code, (await Service().Handle(new GetLinearConnectionRequest(), Token)).Error.Code);
            Assert.Equal(0, _facts.Reads);
        }

        using var entered = _slice.Callers.Enter(CallerContext.Remote(DeviceId.New(ids), ids));
        Assert.True((await Service().Handle(new GetLinearConnectionRequest(), Token)).IsSuccess);
    }

    // why: a paired phone reads this view, so a field that could hold a key has to be a decision somebody makes here
    [Fact]
    public void The_view_has_no_field_for_a_key()
    {
        Assert.Equal(["CheckedAt", "State"], Fields(typeof(LinearKeyStateView)), StringComparer.Ordinal);
        Assert.Equal(["Id", "Key", "Name"], Fields(typeof(LinearConnectionTeamView)), StringComparer.Ordinal);   // a team's Key is its short name, such as ENG
        Assert.Equal(["Read", "Teams", "Write"], Fields(typeof(LinearConnectionView)), StringComparer.Ordinal);
    }

    private static string[] Fields(Type type) => [.. type.GetProperties().Select(static p => p.Name).Order(StringComparer.Ordinal)];

    [Fact]
    public async Task A_failing_read_is_that_error()
    {
        using var entered = _slice.Callers.Enter(A.Caller().Human().Build());
        _ = _facts.Failing(SindriErrors.ProfileMissing.With("no profile"));

        var result = await Service().Handle(new GetLinearConnectionRequest(), Token);

        Expect.Equal(SindriErrors.ProfileMissing.Code, result.Error.Code);
    }
}
