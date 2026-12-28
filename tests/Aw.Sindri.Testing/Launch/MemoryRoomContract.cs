using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Xunit;

namespace Aw.Sindri.Testing.Launch;

/// <summary>What every <see cref="IMemoryRoom"/> does.</summary>
[Lane(TestLane.Unit)]
public abstract class MemoryRoomContract
{
    /// <summary>A room with memory enough, or too little.</summary>
    /// <param name="low">True for too little.</param>
    /// <returns>The room.</returns>
    protected abstract IMemoryRoom Room(bool low);

    [Fact]
    public async Task Nothing_waits_with_memory_enough() => Expect.True(await Room(low: false).Waits(TestContext.Current.CancellationToken) is null);

    [Fact]
    public async Task A_start_with_low_memory_waits_and_is_told_why() => Expect.True((await Room(low: true).Waits(TestContext.Current.CancellationToken))?.StartsWith(MemoryWaits.Sentence, StringComparison.Ordinal) == true);
}
