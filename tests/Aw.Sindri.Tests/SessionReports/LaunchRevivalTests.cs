using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.NeedsYou;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.SessionReports;

/// <summary>A lost agent that reports again (issue 6385): shown, and live again only on a person's word.</summary>
[Lane(TestLane.Unit)]
public sealed class LaunchRevivalTests
{
    private static readonly LaunchSecret _secret = new(FakeLaunchFiles.DefaultProof);
    private readonly SessionHarness _s = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_lost_step_stays_ended_so_it_never_has_a_second_agent()
    {
        await Lost(run: "ticket-triage@1:1", node: "build");

        await _s.Revival().Refused(A.FirstLaunchId, _secret, Token);
        var revived = await _s.Revival().Revive(A.FirstLaunchId, Token);

        Assert.True(revived.IsError);
        Assert.DoesNotContain(EventTypes.LaunchReturned, Types, StringComparer.Ordinal);
        Assert.DoesNotContain(EventTypes.LaunchRevived, Types, StringComparer.Ordinal);
        Assert.True(_s.Files.Verify(A.FirstLaunchId, _secret).IsError);
    }

    private async Task Lost(string? run = null, string? node = null)
    {
        await _s.Started(run: run, node: node);
        _s.Liveness.Beat(A.FirstLaunchId, _s.Now);
        _s.Views.Slice.Clock.Advance(TimeSpan.FromMinutes(5));
        Assert.True(await _s.Events().EndIfSilent(A.FirstLaunchId, Token));
        await _s.Views.Fold(EventTypes.SessionEnded, new SessionEnded(A.FirstLaunchId, SessionEndReason.Lost, ExitCode: null));
    }

    private async Task<long> Turned() => (await _s.Views.Views.Get<LaunchRow>(ViewNames.Launches, A.FirstLaunchId.Value, Token)).Value!.Turned;

    private IEnumerable<string> Types => _s.Views.Slice.Store.Events.Select(static e => e.Envelope.Type);

    [Fact]
    public async Task A_heartbeat_alone_is_noted_once_and_brings_nothing_back()
    {
        await Lost();

        await _s.Revival().Refused(A.FirstLaunchId, _secret, Token);
        await _s.Revival().Refused(A.FirstLaunchId, _secret, Token);

        Expect.Equal(1, Types.Count(static t => string.Equals(t, EventTypes.LaunchReturned, StringComparison.Ordinal)));
        Assert.DoesNotContain(EventTypes.LaunchRevived, Types, StringComparer.Ordinal);
        Assert.True(_s.Files.Verify(A.FirstLaunchId, _secret).IsError);
    }

    [Fact]
    public async Task A_person_brings_it_back_and_a_second_loss_is_recorded_again()
    {
        await Lost();
        await _s.Revival().Refused(A.FirstLaunchId, _secret, Token);

        var revived = await _s.Revival().Revive(A.FirstLaunchId, Token);

        Assert.True(revived.IsSuccess, revived.IsError ? revived.Error.Message : null);
        var back = Assert.Single(_s.Views.Slice.Store.Events, static e => string.Equals(e.Envelope.Type, EventTypes.LaunchRevived, StringComparison.Ordinal));
        await _s.Views.Apply([back]);
        Assert.Equal(back.Sequence, await Turned());   // the card seat's number moves with a revival
        Assert.True(_s.Files.Verify(A.FirstLaunchId, _secret).IsSuccess);
        _s.Views.Slice.Clock.Advance(TimeSpan.FromMinutes(5));
        Assert.True(await _s.Events().EndIfSilent(A.FirstLaunchId, Token));
        Expect.Equal(2, Types.Count(static t => string.Equals(t, EventTypes.SessionEnded, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_launch_that_stopped_beating_again_cannot_be_brought_back()
    {
        await Lost();
        await _s.Revival().Refused(A.FirstLaunchId, _secret, Token);
        _s.Views.Slice.Clock.Advance(LaunchRules.LostAfter);

        await _s.Revival().SweepSilent(_s.Views.Views, Token);
        var revived = await _s.Revival().Revive(A.FirstLaunchId, Token);

        Assert.True(revived.IsError);
        Expect.Equal(2, Types.Count(static t => string.Equals(t, EventTypes.LaunchReturned, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_launch_lost_longer_than_the_lease_cannot_be_brought_back()
    {
        await Lost();
        _s.Views.Slice.Clock.Advance(LaunchRules.Lease);

        await _s.Revival().Refused(A.FirstLaunchId, _secret, Token);
        var revived = await _s.Revival().Revive(A.FirstLaunchId, Token);

        Assert.True(revived.IsError);
        Assert.DoesNotContain(EventTypes.LaunchReturned, Types, StringComparer.Ordinal);
    }

    [Fact]
    public async Task The_row_names_the_agent_and_the_time_and_goes_when_the_time_is_over()
    {
        await Lost();
        await _s.Revival().Refused(A.FirstLaunchId, _secret, Token);

        var shown = Returned()[^1];
        var row = NeedsYouRows.ForAgentBack(shown, _s.Now, repo: null).Value!;
        _s.Views.Slice.Clock.Advance(LaunchRules.Lease);
        await _s.Revival().Refused(A.FirstLaunchId, _secret, Token);
        await _s.Revival().SweepSilent(_s.Views.Views, Token);

        Assert.Contains(shown.Agent!.Value.Value, row.Title, StringComparison.Ordinal);
        Assert.Contains(shown.Until!.Value.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture), row.Title, StringComparison.Ordinal);   // Home shows the title alone
        Assert.Equal(NeedsYouKind.AgentBack, row.Kind);   // the app drops 'park' rows
        Assert.Equal(ActionId.From("ReviveSession"), row.PrimaryAction);
        Assert.False(Returned()[^1].Running);
    }

    [Fact]
    public async Task The_row_says_in_words_when_the_agent_was_lost_and_names_the_repo()
    {
        var repo = RepoName.From("demo");
        _ = await _s.Views.Slice.HoldLease();
        await _s.Views.Item(repo);
        await Lost();
        var lost = _s.Now;
        _s.Views.Slice.Clock.Advance(TimeSpan.FromMinutes(7));
        await _s.Revival().Refused(A.FirstLaunchId, _secret, Token);

        await _s.Views.Fold(EventTypes.LaunchReturned, Returned()[^1]);

        var row = Assert.Single((await _s.Views.Views.List<NeedsYouRowRecord>(ViewNames.NeedsYou, Token)).Value).Row;
        Assert.Equal(lost.ToString("'lost at 'HH:mm", System.Globalization.CultureInfo.InvariantCulture), row.Label);
        Assert.Equal(repo, row.Repo);
    }

    private List<LaunchReturned> Returned() =>
        [.. _s.Views.Slice.Store.Events.Where(static e => string.Equals(e.Envelope.Type, EventTypes.LaunchReturned, StringComparison.Ordinal))
            .Select(e => _s.Views.Slice.Events.Payload<LaunchReturned>(e).Value)];

    [Fact]
    public async Task A_later_launch_of_the_item_keeps_the_lost_one_ended_and_is_named()
    {
        await Lost();
        await _s.Revival().Refused(A.FirstLaunchId, _secret, Token);
        var later = LaunchId.From("LCH-00000000000000000000000000000002");
        await _s.Views.Request(later, AgentId.From("claude-code"));

        var revived = await _s.Revival().Revive(A.FirstLaunchId, Token);

        Assert.True(revived.IsError);
        Assert.Contains(later.Value, revived.Error.Message, StringComparison.Ordinal);
    }
}
