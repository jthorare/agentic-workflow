using System.Globalization;
using System.Reflection;
using System.Text;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Widgets;

namespace Aw.Sindri.Ui.Phone.Tests.Widgets;

/// <summary>
/// Tests for canonical <see cref="WidgetSnapshot"/>, <see cref="WidgetSnapshotCodec"/>, and <see cref="WidgetSnapshotStore"/> verifying 64 KB caps,
/// monotonic AsOf across instances and wipes, concurrency serialization, storage error propagation, safe disposal, scrubbing, and zero Avalonia types.
/// </summary>
[Trait("Lane", "unit")]
public sealed class WidgetSnapshotStoreTests
{
    [Fact]
    public async Task WidgetSnapshot_enforces_64KB_cap_monotonic_AsOf_IRedactor_AllComputers_and_wipe()
    {
        var storage = new InMemoryWidgetSnapshotStorage();
        using var store = new WidgetSnapshotStore(storage);
        var t1 = KnownInstants.Epoch;
        var ct = TestContext.Current.CancellationToken;

        var loaded = await AssertScrubbedWriteAndAggregateAsync(storage, store, t1, ct);
        await AssertMonotonicAsOfAsync(store, loaded, t1, ct);
        await AssertWipeAsync(storage, store, ct);
        await AssertSizeCapsAsync(storage, store, t1, ct);
        AssertZeroCredentialFields();
    }

    [Fact]
    public async Task WidgetSnapshotStore_enforces_write_size_cap_gate_cross_instance_AsOf_and_wipe_high_water()
    {
        var storage = new InMemoryWidgetSnapshotStorage();
        using var store1 = new WidgetSnapshotStore(storage);
        using var store2 = new WidgetSnapshotStore(storage);
        var t1 = KnownInstants.Epoch;
        var ct = TestContext.Current.CancellationToken;

        var untrimmable = Enumerable.Range(0, 500)
            .Select(i => new WidgetComputerSummary($"mac-{i.ToString(CultureInfo.InvariantCulture)}-{new string('x', 80)}", $"Mac {new string('y', 80)}", 1, 1, 1, [], [], []))
            .ToList();
        var tooLarge = await store1.WriteAsync(WidgetSnapshot.Build(t1, untrimmable), ct);
        Assert.True(tooLarge.IsError);
        Assert.Equal("AW-WIDGET-002", tooLarge.Error.Code);
        Assert.Null(storage.SnapshotBytes());

        Assert.True((await store1.WriteAsync(WidgetSnapshot.Build(t1, [new WidgetComputerSummary("a", "A", 1, 0, 0, [], [], [])]), ct)).Value);
        Assert.True((await store2.WriteAsync(WidgetSnapshot.Build(t1.AddMinutes(5), [new WidgetComputerSummary("b", "B", 2, 0, 0, [], [], [])]), ct)).Value);
        var staleCrossInstance = await store1.WriteAsync(WidgetSnapshot.Build(t1.AddMinutes(2), [new WidgetComputerSummary("c", "C", 3, 0, 0, [], [], [])]), ct);
        Assert.True(staleCrossInstance.IsSuccess && !staleCrossInstance.Value);

        Assert.True((await store2.WipeAsync(computerId: null, ct)).IsSuccess);
        var resurrected = await store2.WriteAsync(WidgetSnapshot.Build(t1.AddMinutes(4), [new WidgetComputerSummary("d", "D", 4, 0, 0, [], [], [])]), ct);
        Assert.True(resurrected.IsSuccess && !resurrected.Value);
        Assert.Null(storage.SnapshotBytes());
    }

    [Fact]
    public async Task WidgetSnapshotStore_serializes_concurrent_writes_and_propagates_storage_read_errors()
    {
        var storage = new InMemoryWidgetSnapshotStorage();
        using var store = new WidgetSnapshotStore(storage);
        var t1 = KnownInstants.Epoch;
        var ct = TestContext.Current.CancellationToken;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        storage.OnBeforeWrite = token =>
        {
            _ = entered.TrySetResult();
            return release.Task.WaitAsync(token);
        };

        var write1 = store.WriteAsync(WidgetSnapshot.Build(t1.AddMinutes(2), []), ct);
        await entered.Task;
        var write2 = store.WriteAsync(WidgetSnapshot.Build(t1.AddMinutes(1), []), ct);
        await Task.Yield();
        Assert.False(write2.IsCompleted);

        storage.OnBeforeWrite = null;
        _ = release.TrySetResult();
        Assert.True((await write1).Value);
        Assert.False((await write2).Value);

        storage.ReadFailure = new Error("AW-TEST-IO", ErrorKind.Unavailable, "disk busy");
        var failedWrite = await store.WriteAsync(WidgetSnapshot.Build(t1.AddMinutes(3), []), ct);
        var failedWipe = await store.WipeAsync("studio", ct);
        Assert.True(failedWrite.IsError && failedWrite.Error.Code == "AW-TEST-IO");
        Assert.True(failedWipe.IsError && failedWipe.Error.Code == "AW-TEST-IO");
    }

    [Fact]
    public async Task WidgetSnapshotStore_dispose_waits_for_inflight_write_and_rejects_new_operations()
    {
        var storage = new InMemoryWidgetSnapshotStorage();
        var store = new WidgetSnapshotStore(storage);
        var ct = TestContext.Current.CancellationToken;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        storage.OnBeforeWrite = token =>
        {
            _ = entered.TrySetResult();
            return release.Task.WaitAsync(token);
        };

        var inflight = store.WriteAsync(WidgetSnapshot.Build(KnownInstants.Epoch, []), ct);
        await entered.Task;
        store.Dispose();
        var afterDispose = await store.ReadAsync(ct);
        _ = release.TrySetResult();

        Assert.True((await inflight).IsSuccess);
        Assert.True(afterDispose.IsError && afterDispose.Error.Code == "AW-WIDGET-004");
    }

    [Fact]
    public void Intents_and_Widgets_types_carry_zero_Avalonia_references()
    {
        var phoneAssembly = typeof(WidgetSnapshot).Assembly;
        var targetTypes = phoneAssembly.GetTypes()
            .Where(static t => t.Namespace is not null
                && (t.Namespace.StartsWith("Aw.Sindri.Ui.Phone.Intents", StringComparison.Ordinal)
                    || t.Namespace.StartsWith("Aw.Sindri.Ui.Phone.Widgets", StringComparison.Ordinal)))
            .ToList();

        Assert.NotEmpty(targetTypes);
        foreach (var type in targetTypes)
        {
            Assert.False(type.BaseType?.FullName?.StartsWith("Avalonia.", StringComparison.Ordinal) == true, type.FullName);
            foreach (var prop in type.GetProperties())
            {
                Assert.False(prop.PropertyType.FullName?.StartsWith("Avalonia.", StringComparison.Ordinal) == true, $"{type.FullName}.{prop.Name}");
            }

            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            {
                Assert.False(field.FieldType.FullName?.StartsWith("Avalonia.", StringComparison.Ordinal) == true, $"{type.FullName}.{field.Name}");
            }
        }
    }

    private static async Task<WidgetSnapshot> AssertScrubbedWriteAndAggregateAsync(
        InMemoryWidgetSnapshotStorage storage,
        WidgetSnapshotStore store,
        DateTimeOffset t1,
        CancellationToken ct)
    {
        var studioItems = Enumerable.Range(1, 7).Select(MakeStudioItem).ToList();
        var workItems = new List<WidgetItemSummary> { new("dec-w1", "Review auth PR", Subtitle: "demo/auth", Urgency: "pulse") };
        var snap1 = WidgetSnapshot.Build(t1,
        [
            new WidgetComputerSummary("studio", "studio-mac", 7, 2, 3, studioItems, [], [], IsOnline: true),
            new WidgetComputerSummary("work", "work-mbp", 1, 1, 1, workItems, [], [], IsOnline: false),
        ]);

        var wrote1 = await store.WriteAsync(snap1, ct);
        Assert.True(wrote1.IsSuccess && wrote1.Value);

        var storedBytes = Assert.NotNull(storage.SnapshotBytes());
        var rawJson = Encoding.UTF8.GetString(storedBytes.Span);
        Assert.True(storedBytes.Length <= WidgetSnapshot.MaxSnapshotBytes);
        Assert.Contains("Merge billing fix", rawJson, StringComparison.Ordinal);
        Assert.DoesNotContain("ghp_" + new string('a', 8), rawJson, StringComparison.Ordinal);
        Assert.DoesNotContain("sk_live_" + new string('b', 8), rawJson, StringComparison.Ordinal);

        var read1 = await store.ReadAsync(ct);
        Assert.True(read1.IsSuccess && read1.Value is not null);
        Assert.Equal(WidgetSnapshot.AllComputersName, read1.Value.AllComputers.ComputerName);
        Assert.Equal(8, read1.Value.AllComputers.NeedsYouCount);
        Assert.Equal(WidgetSnapshot.MaxItemsPerSection, read1.Value.Computers[0].NeedsYou.Count);
        Assert.Equal("dec-1", read1.Value.AllComputers.NeedsYou[0].Id);
        return read1.Value;
    }

    private static WidgetItemSummary MakeStudioItem(int i)
    {
        var n = i.ToString(CultureInfo.InvariantCulture);
        var ghToken = "ghp_" + new string('a', 36);
        var stripeKey = "sk_live_" + new string('b', 28);
        return new WidgetItemSummary(
            $"dec-{n}",
            i == 1 ? $"Merge billing fix {ghToken}" : $"Studio task {n}",
            Subtitle: $"api_key={stripeKey}",
            Urgency: i == 1 ? "pulse" : "calm",
            HighRisk: i == 1);
    }

    private static async Task AssertMonotonicAsOfAsync(WidgetSnapshotStore store, WidgetSnapshot current, DateTimeOffset t1, CancellationToken ct)
    {
        var wroteOlder = await store.WriteAsync(WidgetSnapshot.Build(t1.AddSeconds(-10), []), ct);
        var wroteEqual = await store.WriteAsync(WidgetSnapshot.Build(t1, []), ct);
        Assert.True(wroteOlder.IsSuccess && !wroteOlder.Value);
        Assert.True(wroteEqual.IsSuccess && !wroteEqual.Value);

        var wroteNewer = await store.WriteAsync(WidgetSnapshot.Build(t1.AddMinutes(1), current.Computers), ct);
        Assert.True(wroteNewer.IsSuccess && wroteNewer.Value);
    }

    private static async Task AssertWipeAsync(InMemoryWidgetSnapshotStorage storage, WidgetSnapshotStore store, CancellationToken ct)
    {
        Assert.True((await store.WipeAsync("studio", ct)).IsSuccess);
        var afterPartial = await store.ReadAsync(ct);
        Assert.True(afterPartial.IsSuccess && afterPartial.Value is not null);
        var only = Assert.Single(afterPartial.Value.Computers);
        Assert.Equal("work", only.ComputerId);
        Assert.Equal(1, afterPartial.Value.AllComputers.NeedsYouCount);

        Assert.True((await store.WipeAsync(computerId: null, ct)).IsSuccess);
        Assert.Null(storage.SnapshotBytes());
        Assert.Null((await store.ReadAsync(ct)).Value);
    }

    private static async Task AssertSizeCapsAsync(
        InMemoryWidgetSnapshotStorage storage,
        WidgetSnapshotStore store,
        DateTimeOffset t1,
        CancellationToken ct)
    {
        var oversized = new byte[WidgetSnapshot.MaxSnapshotBytes + 1];
        Array.Fill(oversized, (byte)' ');
        storage.SetRawBytes(oversized);
        var oversizedRead = await store.ReadAsync(ct);
        Assert.True(oversizedRead.IsError);
        Assert.Equal("AW-WIDGET-002", oversizedRead.Error.Code);

        var hugeComputers = Enumerable.Range(0, 60)
            .Select(i =>
            {
                var n = i.ToString(CultureInfo.InvariantCulture);
                return new WidgetComputerSummary(
                    $"mac-{n}",
                    $"mac-{n}",
                    5,
                    5,
                    5,
                    [.. Enumerable.Range(0, 5).Select(j => new WidgetItemSummary($"n-{n}-{j.ToString(CultureInfo.InvariantCulture)}", new string('T', 400), new string('S', 300)))],
                    [],
                    []);
            })
            .ToList();
        var serialized = WidgetSnapshotCodec.Serialize(WidgetSnapshot.Build(t1.AddMinutes(5), hugeComputers));
        Assert.True(serialized.IsSuccess && serialized.Value.Length <= WidgetSnapshot.MaxSnapshotBytes);
    }

    private static void AssertZeroCredentialFields()
    {
        var forbidden = new[] { "token", "secret", "password", "key", "credential", "private" };
        var modelTypes = new[] { typeof(WidgetSnapshot), typeof(WidgetComputerSummary), typeof(WidgetItemSummary) };
        foreach (var type in modelTypes)
        {
            foreach (var prop in type.GetProperties())
            {
                Assert.DoesNotContain(forbidden, f => prop.Name.Contains(f, StringComparison.OrdinalIgnoreCase));
            }
        }
    }
}
