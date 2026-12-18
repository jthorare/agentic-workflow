using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Infrastructure.Linear;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.LinearTriage;

/// <summary>Runs <see cref="LinearTriageStoreContractTests"/> against <see cref="FileLinearTriageStore"/> plus restart, damaged JSON, and null JSON safety checks.</summary>
[Lane(TestLane.Integration)]
public sealed class FileLinearTriageStoreContractTests : LinearTriageStoreContractTests, IDisposable
{
    private static readonly DateTimeOffset _at = new(2026, 12, 18, 2, 0, 0, TimeSpan.Zero);
    private readonly TempHome _home = new();

    public void Dispose() => _home.Dispose();

    private string FilePath => Path.Combine(_home.Path, "linear", "triage-state.json");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    protected override ILinearTriageStore Create() => new FileLinearTriageStore(FilePath);

    [Fact]
    public async Task State_survives_restart_on_new_store_instance()
    {
        var first = Create();
        var record = new LinearTriageRecord("SPL-301", LinearTriageActionKind.Accept, _at, SnoozeUntil: null, DuplicateOf: null, RunRef: null, SyncedToLinear: true, "Accepted SPL-301");
        var receipt = new LinearTriageReceipt("44444444-5555-4666-8777-888888888888", "SPL-301", LinearTriageActionKind.Accept, SyncedToLinear: true, RunRef: null, WorkflowStatus: null, "Accepted SPL-301", _at);
        Assert.True((await first.MarkOnCallBaseline(_at, Token)).IsSuccess);
        Assert.True((await first.RecordAction(record, receipt, Token)).IsSuccess);
        Assert.True((await first.RecordOnCallDelivery("del-restart", Token)).IsSuccess);

        var reloaded = await Create().Read(Token);

        Assert.True(reloaded.IsSuccess);
        Assert.Equal(_at, reloaded.Value.OnCallBaselineAt);
        Assert.Equal(record, reloaded.Value.Decisions["SPL-301"]);
        Assert.Equal(receipt, reloaded.Value.Receipts[receipt.ClientKey]);
        Assert.Contains("del-restart", reloaded.Value.SeenDeliveries);
    }

    [Fact]
    public async Task Refuses_damaged_json_without_overwriting_bytes()
    {
        var original = "{damaged"u8.ToArray();
        _ = Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);   // why: FilePath always has the temp linear directory
        await File.WriteAllBytesAsync(FilePath, original, Token);
        var store = Create();

        var read = await store.Read(Token);
        var write = await store.MarkOnCallBaseline(_at, Token);

        Assert.True(read.IsError);
        Assert.Equal(SindriErrors.LedgerUnavailable.Code, read.Error.Code);
        Assert.Contains(FilePath, read.Error.Message, StringComparison.Ordinal);
        Assert.True(write.IsError);
        Assert.Equal(SindriErrors.LedgerUnavailable.Code, write.Error.Code);
        Assert.Equal(original, await File.ReadAllBytesAsync(FilePath, Token));
    }

    [Fact]
    public async Task Refuses_null_json_literal_without_overwriting_bytes()
    {
        var original = "null"u8.ToArray();
        _ = Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);   // why: FilePath always has the temp linear directory
        await File.WriteAllBytesAsync(FilePath, original, Token);
        var store = Create();

        var read = await store.Read(Token);
        var write = await store.RecordOnCallDelivery("del-null", Token);

        Assert.True(read.IsError);
        Assert.Equal(SindriErrors.LedgerUnavailable.Code, read.Error.Code);
        Assert.Contains(FilePath, read.Error.Message, StringComparison.Ordinal);
        Assert.True(write.IsError);
        Assert.Equal(SindriErrors.LedgerUnavailable.Code, write.Error.Code);
        Assert.Equal(original, await File.ReadAllBytesAsync(FilePath, Token));
    }

    [Fact]
    public async Task Write_leaves_no_temp_files_in_directory()
    {
        var store = Create();
        Assert.True((await store.MarkOnCallBaseline(_at, Token)).IsSuccess);

        var files = Directory.GetFiles(Path.GetDirectoryName(FilePath)!);   // why: FilePath always has the temp linear directory
        Assert.Equal([FilePath], files);
    }
}
