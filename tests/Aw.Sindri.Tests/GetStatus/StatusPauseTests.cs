using Aw.Sindri.Core;
using Aw.Sindri.Core.Health;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Features.GetStatus;
using Aw.Sindri.Features.PingProcess;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.GetStatus;

/// <summary>What a person reads about a pause of the writes (issue 7057): while it lasts, and after it.</summary>
public sealed class StatusPauseTests
{
    private readonly ViewsHarness _v = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<GetStatusResponse> Status()
    {
        _v.Slice.Profiles.Live = SliceHarness.Profile("5s");
        _v.Publish(stalledAt: null);
        var service = new GetStatusService(_v.Slice.Held, new ProfileReads(_v.Slice.Profiles, _v.Slice.Profiles), _v.Slice.Store, _v.Progress,
            new HealthServiceRows(_v.Views, [], clock: _v.Slice.Clock), new InMemorySessionSnapshot());
        return (await service.Handle(new GetStatusRequest(), Ct)).Value;
    }

    private async Task<LeaseGrant> Pause()
    {
        var grant = await _v.Slice.HoldLease();
        Assert.True(_v.Slice.Held.PauseWrites(grant, _v.Slice.Clock.GetUtcNow()));
        return grant;
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_paused_Sindri_runs_and_says_that_it_goes_on_by_itself()
    {
        var grant = await Pause();

        var status = await Status();
        var ping = (await new PingProcessService(_v.Slice.Held, _v.Slice.Probe).Handle(new PingProcessRequest(), Ct)).Value;

        Assert.Equal((true, grant.Holder.Pid, grant.Epoch), (status.Running, status.Pid, status.Epoch));
        Assert.Equal(grant.Epoch, ping.Epoch);   // why: a client compares it with control.json; 0 would read as not running
        var problem = Assert.Single(status.Health!.Problems, static p => string.Equals(p.Code, SindriErrors.LeasePaused.Code, StringComparison.Ordinal));   // why: status always folds the health
        Assert.Contains("goes on by itself", problem.Text, StringComparison.Ordinal);
        Assert.NotEqual(HealthWord.Healthy, status.Health.Word);
        Assert.DoesNotContain(status.Health.Problems, static p => p.Text.Contains("isn't running", StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task After_a_pause_the_line_stays_for_twelve_hours_and_the_word_does_not_change()
    {
        var before = (await Status()).Health!.Word;   // why: status always folds the health; here Sindri holds no lease yet
        var grant = await Pause();
        _v.Slice.Clock.Advance(TimeSpan.FromSeconds(52));
        Assert.True(_v.Slice.Held.ResumeWrites(grant with { Epoch = grant.Epoch + 1 }, _v.Slice.Clock.GetUtcNow()));
        _v.Slice.Clock.Advance(TimeSpan.FromHours(3));

        var later = await Status();
        _v.Slice.Clock.Advance(TimeSpan.FromHours(10));
        var muchLater = await Status();

        Assert.Equal(HealthWord.Degraded, before);
        Assert.Equal(HealthWord.Healthy, later.Health!.Word);   // why: status always folds the health
        Assert.Equal("This computer was very busy, so Sindri saved nothing for 52 s. It went on by itself 3 h ago. Check a change that you made in that time.", Assert.Single(later.Health.Problems).Text);
        Assert.Empty(muchLater.Health!.Problems);   // why: status always folds the health
    }
}
