using System.Text;
using Aw.Sindri.Ui.Phone.Widgets;

namespace Aw.Sindri.Ui.Phone.Tests.Widgets;

/// <summary>Shared contract suite that every <see cref="IWidgetSnapshotStorage"/> adapter (in-memory fake and iOS App Group file adapter) must pass.</summary>
public abstract class WidgetSnapshotStorageContract
{
    /// <summary>Creates an empty isolated storage instance.</summary>
    protected abstract IWidgetSnapshotStorage CreateStorage();

    [Fact]
    public async Task ReadBytesAsync_returns_null_when_empty()
    {
        var storage = CreateStorage();
        var result = await storage.ReadBytesAsync(TestContext.Current.CancellationToken);
        Assert.True(result.IsSuccess);
        Assert.Null(result.Value);
    }

    [Fact]
    public async Task WriteBytesAsync_roundtrips_and_overwrites_atomically()
    {
        var storage = CreateStorage();
        var ct = TestContext.Current.CancellationToken;
        var first = Encoding.UTF8.GetBytes("""{"v":1}""");
        var second = Encoding.UTF8.GetBytes("""{"v":2}""");

        Assert.True((await storage.WriteBytesAsync(first, ct)).IsSuccess);
        Assert.Equal(first, (await storage.ReadBytesAsync(ct)).Value);

        Assert.True((await storage.WriteBytesAsync(second, ct)).IsSuccess);
        Assert.Equal(second, (await storage.ReadBytesAsync(ct)).Value);
    }

    [Fact]
    public async Task DeleteAsync_clears_existing_payload_and_is_idempotent_when_absent()
    {
        var storage = CreateStorage();
        var ct = TestContext.Current.CancellationToken;

        Assert.True((await storage.DeleteAsync(ct)).IsSuccess);
        Assert.True((await storage.WriteBytesAsync(Encoding.UTF8.GetBytes("{}"), ct)).IsSuccess);
        Assert.True((await storage.DeleteAsync(ct)).IsSuccess);
        Assert.Null((await storage.ReadBytesAsync(ct)).Value);
        Assert.True((await storage.DeleteAsync(ct)).IsSuccess);
    }

    [Fact]
    public async Task Operations_honor_pre_cancelled_tokens()
    {
        var storage = CreateStorage();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => storage.ReadBytesAsync(cts.Token));
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => storage.WriteBytesAsync(Encoding.UTF8.GetBytes("{}"), cts.Token));
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => storage.DeleteAsync(cts.Token));
    }
}
