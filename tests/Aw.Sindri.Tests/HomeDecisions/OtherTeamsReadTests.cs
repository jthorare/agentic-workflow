using Aw.Kernel.Testing;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Features.HomeDecisions;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.HomeDecisions;

/// <summary>The teams that are no longer selected are read side by side, so one that hangs does not hold up the others (#5487).</summary>
[Lane(TestLane.Unit)]
public sealed class OtherTeamsReadTests
{
    private static readonly DateTimeOffset _now = HomeRowSamples.Since;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Each_other_team_is_asked_before_any_of_them_has_answered()
    {
        var reader = new SideBySideReader(others: 2);
        var source = new MetaOwnerQueueSource(reader, new PassThroughScrubber());
        IReadOnlyList<HomeRow> held = [.. await Rows(source, reader, "aw-dec16"), .. await Rows(source, reader, "aw-dec17")];
        reader.Selected = "aw-dec18";

        var read = await source.Read(held, _now, Token).AsTask().WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, Token);

        Assert.True(read.Read.Ok, read.Read.Reason);
    }

    // one held row for a question of the team
    private static async Task<IReadOnlyList<HomeRow>> Rows(MetaOwnerQueueSource source, SideBySideReader reader, string team)
    {
        reader.Selected = team;
        var sightings = (await source.Read([], _now, Token)).Sightings;
        return HomePlanFold.Apply([], HomeDecisionReconcile.Plan(sightings, [], [], _now));
    }

    // The selected team answers at once; the others answer only when every one of them has been asked.
    private sealed class SideBySideReader(int others) : IMetaTeamReader
    {
        private readonly TaskCompletionSource _allAsked = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _asked;

        public string Selected { get; set; } = string.Empty;

        public ValueTask<MetaTeamRead> Read(CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<MetaPrGate> ReadPrGate(string? team, int pr, CancellationToken cancellationToken) => throw new NotSupportedException();

        public async ValueTask<MetaBoardRead> ReadBoard(string? team, CancellationToken cancellationToken)
        {
            if (team is null)
            {
                var open = new MetaOwnerQuestion(3, "lane", "Ours?", _now, Answer: null, AnsweredAt: null);
                return new MetaBoardRead(Selected, MetaReadOutcome.Database, [open], [], [], Problem: null);
            }

            if (Interlocked.Increment(ref _asked) == others)
            {
                _allAsked.SetResult();
            }

            await _allAsked.Task.WaitAsync(cancellationToken);
            return new MetaBoardRead(team, MetaReadOutcome.Database, [], [], [], Problem: null);
        }
    }
}
