using Aw.Sindri.Core;
using Aw.Sindri.Core.Reviews.Recheck;
using Aw.Sindri.Infrastructure.Reviews.Recheck;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Reviews.Recheck;

/// <summary>The slot store's lock has a deadline (issue 5222, PR 14): a stuck holder never hangs a replace.</summary>
public sealed class FileRecheckSlotsLockTests : IDisposable
{
    private readonly TempHome _home = new();

    public void Dispose() => _home.Dispose();

    [Fact, Trait("Lane", "integration")]
    public async Task A_lock_held_past_the_deadline_refuses_the_replace_and_stores_nothing()
    {
        var key = RecheckKey.Pull(4242, 7);
        using var store = new FileRecheckSlots(new FakeSindriHome(_home.Path), TimeSpan.FromMilliseconds(100));
        var folder = Path.Combine(_home.Path, "reviews", "recheck", "slots");
        _ = Directory.CreateDirectory(folder);
        await using var stuck = new FileStream(Path.Combine(folder, "slots.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

        // why: without a deadline the replace would wait forever; the test's own 3 s cancel turns that into a failure, not a hang
        using var cap = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cap.CancelAfter(TimeSpan.FromSeconds(3));

        var result = await store.Replace(RecheckSlot.Empty(key), RecheckFencing.Invalidate(RecheckSlot.Empty(key)), cap.Token);

        Assert.Equal(SindriErrors.RecheckSlotUnreadable.Code, result.Error.Code);
        Assert.Equal(0L, (await store.Read(key, TestContext.Current.CancellationToken)).Value.Generation);
    }
}
