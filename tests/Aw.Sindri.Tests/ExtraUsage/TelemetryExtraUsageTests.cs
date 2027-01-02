using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Billing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Telemetry;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Billing;
using Aw.Sindri.Tests.Sandbox.Egress;

namespace Aw.Sindri.Tests.ExtraUsage;

/// <summary>telemetry.db keeps the asks, and an approval lets exactly one request of its launch past the daily cap.</summary>
[Lane(TestLane.Integration)]
public sealed class TelemetryExtraUsageTests : ExtraUsageStoreContract, IAsyncDisposable
{
    private static readonly DateTimeOffset _noon = new(2027, 1, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly LaunchId _launch = A.FirstLaunchId;

    private readonly TempDirectory _temp = new();
    private TelemetryDatabase? _db;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string DbPath => Path.Combine(_temp.Path, TelemetryDatabase.FileName);

    protected override async Task<IExtraUsageStore> Create() => await Open();

    public async ValueTask DisposeAsync()
    {
        if (_db is not null)
        {
            await _db.DisposeAsync();
        }

        _temp.Dispose();
    }

    [Fact]
    public async Task An_approval_lets_one_request_of_its_launch_past_the_cap()
    {
        var db = await AtTheCap();
        _ = await db.RefusedAsync(_launch, 400, _noon, Token);
        Assert.True((await db.DecideAsync(new(_launch, ExtraUsageAction.Approve, 500), _noon, Token)).IsSuccess);

        var other = await db.ReserveAsync("LCH-000000000000000000000000000000aa", 400, _noon, Token);
        var tooBig = await db.ReserveAsync(_launch.Value, 501, _noon, Token);
        var approved = await db.ReserveAsync(_launch.Value, 400, _noon, Token);
        var second = await db.ReserveAsync(_launch.Value, 400, _noon, Token);

        Assert.Equal(SindriErrors.QuotaCapReached.Code, other.Error.Code);
        Assert.Equal(SindriErrors.QuotaCapReached.Code, tooBig.Error.Code);
        Assert.True(approved.IsSuccess);
        Assert.Equal(SindriErrors.QuotaCapReached.Code, second.Error.Code);
        Assert.Equal(approved.Value.Id.Value, await ConsumedBy());
        Assert.Empty((await db.ListAsync(_noon, Token)).Value);
    }

    [Fact]
    public async Task A_bigger_refusal_takes_the_unused_approval_back()
    {
        var db = await AtTheCap();
        _ = await db.RefusedAsync(_launch, 400, _noon, Token);
        _ = await db.DecideAsync(new(_launch, ExtraUsageAction.Approve), _noon, Token);
        Assert.Equal(ExtraUsageState.Asking, (await db.RefusedAsync(_launch, 2_000, _noon, Token)).Value.State);

        Assert.True((await db.ReserveAsync(_launch.Value, 400, _noon, Token)).IsError);
    }

    [Theory]
    [InlineData(ExtraUsageAction.Pause)]
    [InlineData(ExtraUsageAction.Fallback)]
    public async Task A_later_answer_takes_an_unused_approval_back(ExtraUsageAction later)
    {
        var db = await AtTheCap();
        _ = await db.RefusedAsync(_launch, 400, _noon, Token);
        _ = await db.DecideAsync(new(_launch, ExtraUsageAction.Approve), _noon, Token);
        _ = await db.DecideAsync(new(_launch, later), _noon, Token);

        Assert.Equal(SindriErrors.QuotaCapReached.Code, (await db.ReserveAsync(_launch.Value, 400, _noon, Token)).Error.Code);
    }

    [Fact]
    public async Task Two_approvals_in_a_row_still_cover_one_request()
    {
        var db = await AtTheCap();
        _ = await db.RefusedAsync(_launch, 400, _noon, Token);
        _ = await db.DecideAsync(new(_launch, ExtraUsageAction.Approve), _noon, Token);
        _ = await db.DecideAsync(new(_launch, ExtraUsageAction.Approve), _noon, Token);

        Assert.True((await db.ReserveAsync(_launch.Value, 400, _noon, Token)).IsSuccess);
        Assert.True((await db.ReserveAsync(_launch.Value, 400, _noon, Token)).IsError);
    }

    [Fact]
    public async Task An_unused_approval_ends_with_its_utc_day()
    {
        var db = await AtTheCap();
        _ = await db.RefusedAsync(_launch, 400, _noon, Token);
        _ = await db.DecideAsync(new(_launch, ExtraUsageAction.Approve), _noon, Token);
        var tomorrow = _noon.AddDays(1);
        Assert.True((await db.ReserveAsync("run", 1_000_000, tomorrow, Token)).IsSuccess);

        Assert.True((await db.ReserveAsync(_launch.Value, 400, tomorrow, Token)).IsError);
    }

    [Fact]
    public async Task An_open_ask_goes_when_as_big_a_request_fits_and_a_pause_refuses_even_a_small_one_until_the_next_day()
    {
        var db = await Open();
        var paused = LaunchId.From("LCH-000000000000000000000000000000aa");
        _ = await db.RefusedAsync(_launch, 400, _noon, Token);
        _ = await db.RefusedAsync(paused, 400, _noon, Token);
        _ = await db.DecideAsync(new(paused, ExtraUsageAction.Pause), _noon, Token);

        Assert.True((await db.ReserveAsync(_launch.Value, 1, _noon, Token)).IsSuccess);
        Assert.Equal(2, (await db.ListAsync(_noon, Token)).Value.Count);   // a small request says nothing about the big one
        Assert.True((await db.ReserveAsync(_launch.Value, 400, _noon, Token)).IsSuccess);
        Assert.Equal(SindriErrors.QuotaCapReached.Code, (await db.ReserveAsync(paused.Value, 1, _noon, Token)).Error.Code);

        Assert.Equal(paused, Assert.Single((await db.ListAsync(_noon, Token)).Value).Launch);
        Assert.True((await db.ReserveAsync(paused.Value, 1, _noon.AddDays(1), Token)).IsSuccess);
    }

    [Fact]
    public async Task An_approval_that_was_not_needed_ends_with_its_ask()
    {
        var db = await Open();
        var busy = await db.ReserveAsync("run", 1_000_000, _noon, Token);
        _ = await db.RefusedAsync(_launch, 400, _noon, Token);
        _ = await db.DecideAsync(new(_launch, ExtraUsageAction.Approve), _noon, Token);
        var free = new ProxyCallRecord("req", "run", "openai", "gpt-5", 1, 1, 0, 0, 0, busy.Value.Id.Value, ErrorSummary: null, _noon);
        Assert.True(await db.SettleCallAsync(busy.Value.Id, free, Token));
        Assert.True((await db.ReserveAsync(_launch.Value, 400, _noon, Token)).IsSuccess);   // it fits by itself
        Assert.Empty((await db.ListAsync(_noon, Token)).Value);
        Assert.True((await db.ReserveAsync("run", 999_600, _noon, Token)).IsSuccess);

        Assert.Equal(SindriErrors.QuotaCapReached.Code, (await db.ReserveAsync(_launch.Value, 400, _noon, Token)).Error.Code);
    }

    [Fact]
    public async Task A_database_of_the_first_version_gets_the_asks_and_keeps_its_rows()
    {
        var db = await AtTheCap();
        _ = await Execute("DROP TABLE quota_asks; PRAGMA user_version = 1;");
        await db.DisposeAsync();

        _db = null;
        db = await Open();

        Assert.True((await db.RefusedAsync(_launch, 400, _noon, Token)).IsSuccess);
        Assert.True((await db.ReserveAsync("run", 1, _noon, Token)).IsError);
    }

    private async Task<TelemetryDatabase> Open()
    {
        _db = new TelemetryDatabase(DbPath, 1m);
        Assert.True((await _db.InitializeAsync(_noon, Token)).IsSuccess);
        return _db;
    }

    private async Task<TelemetryDatabase> AtTheCap()
    {
        var db = await Open();
        Assert.True((await db.ReserveAsync("run", 1_000_000, _noon, Token)).IsSuccess);
        return db;
    }

    private Task<object?> Execute(string sql) => Scalar(sql);

    private async Task<string?> ConsumedBy() => await Scalar("SELECT reservation_id FROM quota_grants WHERE consumed_at IS NOT NULL;") as string;

    private async Task<object?> Scalar(string sql)
    {
        await using var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={DbPath};Pooling=false");
        await connection.OpenAsync(Token);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return await command.ExecuteScalarAsync(Token);
    }
}
