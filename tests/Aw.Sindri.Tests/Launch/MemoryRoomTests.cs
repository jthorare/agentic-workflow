using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing.Launch;

namespace Aw.Sindri.Tests.Launch;

[Lane(TestLane.Unit)]
public sealed class MemoryRoomTests : MemoryRoomContract
{
    private const long Gib = 1024L * 1024 * 1024;

    protected override IMemoryRoom Room(bool low) => Room(low ? Gib : 4 * Gib, 2 * Gib);

    private static MemoryRoom Room(long? available, long needed) => new(_ => ValueTask.FromResult(available), _ => ValueTask.FromResult(needed));

    [Fact]
    public async Task Unreadable_memory_and_a_check_that_is_off_hold_nothing()
    {
        Assert.Null(await Room(available: null, 2 * Gib).Waits(TestContext.Current.CancellationToken));
        Assert.Null(await Room(available: 1, needed: 0).Waits(TestContext.Current.CancellationToken));
    }
}
