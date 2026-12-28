using Aw.Kernel.Testing;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing.Launch;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Agents that come back together start a few at a time (issue 7063).</summary>
[Lane(TestLane.Unit)]
public sealed class TogetherPaceTests
{
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly FakeMemoryRoom _room = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Three_start_and_the_next_three_only_at_the_next_look()
    {
        var pace = new TogetherPace(_room, _clock);

        Assert.Equal([null, null, null, TogetherPace.Turn], await Four(pace));

        _clock.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal([null, null, null, TogetherPace.Turn], await Four(pace));
    }

    [Fact]
    public async Task Low_memory_holds_every_start_and_uses_up_no_place()
    {
        var pace = new TogetherPace(_room, _clock);
        _room.Low = "Waits for memory";
        Assert.Equal(["Waits for memory", "Waits for memory", "Waits for memory", "Waits for memory"], await Four(pace));

        _room.Low = null;
        Assert.Equal([null, null, null, TogetherPace.Turn], await Four(pace));
    }

    private static async Task<IReadOnlyList<string?>> Four(TogetherPace pace)
    {
        var notes = new List<string?>();
        for (var i = 0; i < 4; i++)
        {
            notes.Add((await pace.Take(Token))?.Note);
        }

        return notes;
    }
}
