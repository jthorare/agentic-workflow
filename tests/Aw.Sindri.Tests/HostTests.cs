using Aw.Kernel.Services;
using Aw.Kernel.Telemetry;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Items;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.NeedsYou;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.CodeIndexReads;
using Aw.Sindri.Features.ContextCalls;
using Aw.Sindri.Features.SweepLostSessions;
using Aw.Sindri.Host;
using Aw.Sindri.Host.Executor;
using Aw.Sindri.Host.Registration;
using Aw.Sindri.Host.Remote;
using Aw.Sindri.Host.Server;
using Aw.Sindri.Infrastructure.Ledger;
using Aw.Sindri.Infrastructure.Workflows;
using Aw.Sindri.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Temporalio.Worker;

namespace Aw.Sindri.Tests;

public sealed class HostTests : IDisposable
{
    private readonly string _stateRoot = Directory.CreateTempSubdirectory("aw-sindri-di-test-").FullName;
    public void Dispose()
    {
        if (Directory.Exists(_stateRoot))
        {
            Directory.Delete(_stateRoot, recursive: true);
        }
    }


    [Fact, Trait("Lane", "unit")]
    public async Task The_hosts_ledger_refuses_every_write_while_the_lease_is_paused()
    {
        await using var provider = Compose().BuildServiceProvider();
        _ = provider.GetRequiredService<TelemetryRuntime>();   // so the container disposes it, as Program.cs does
        var held = provider.GetRequiredService<HeldLease>();
        var grant = new LeaseGrant(FakeProcessProbe.Holder(1), 1, DateTimeOffset.UnixEpoch);
        held.Hold(grant);
        _ = held.PauseWrites(grant, DateTimeOffset.UnixEpoch);

        var refused = await provider.GetRequiredService<LedgerDatabase>().BeginWrite(TestContext.Current.CancellationToken);

        Assert.Equal(SindriErrors.LeasePaused.Code, refused.Error.Code);   // why (issue 7057): the container hands the ledger the one held lease
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_hosts_workflow_worker_waits_out_a_pause_of_the_writes()
    {
        await using var provider = Compose().BuildServiceProvider();
        _ = provider.GetRequiredService<TelemetryRuntime>();   // so the container disposes it, as Program.cs does

        var worker = provider.GetRequiredService<TemporalWorkerOptions>();

        Assert.Contains(worker.Interceptors ?? [], static i => i is PauseInterceptor);   // why (issue 7057): without it a pause of more than 51 s fails the runs
    }

    [Fact, Trait("Lane", "unit")]
    public void Every_registered_service_resolves_in_a_scope()
    {
        var services = Compose();
        var serviceTypes = services
            .Select(d => d.ServiceType)
            .Where(t => t.IsGenericType && t.GetGenericTypeDefinition() == typeof(IService<,>))
            .ToList();

        using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        _ = provider.GetRequiredService<TelemetryRuntime>();   // so the container disposes it, as Program.cs does
        using var scope = provider.CreateScope();

        Assert.NotEmpty(serviceTypes);
        Assert.All(serviceTypes, t => Assert.NotNull(scope.ServiceProvider.GetRequiredService(t)));
    }

    [Fact, Trait("Lane", "unit")]
    public void The_serve_composition_validates_and_resolves_its_background_services()
    {
        using var provider = Compose().AddSindriServe().AddOptions().BuildServiceProvider(   // AddOptions: the web host's options (Kestrel's, for ServePort)
            new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        _ = provider.GetRequiredService<TelemetryRuntime>();

        var hosted = provider.GetServices<IHostedService>().ToList();

        // why: names, not a count, so two changes that each add a service cannot merge into a red main; one per line, A to Z
        string[] expected =
        [
            nameof(AnswerRerunHost),
            nameof(BoardRunOutcomesHost),
            nameof(CardWakeDeliveryHost),
            nameof(ContextWarmHost),
            nameof(ExecutorService),
            nameof(GraphRunRecoveryHost),
            nameof(InboxTriageDispatchHost),
            nameof(JobRecoveryHost),
            nameof(LauncherHost),
            nameof(LeaseRenewer),
            nameof(LostSessionsHost),
            nameof(MateForwarderService),
            nameof(MateHost),
            nameof(ProfileWatch),
            nameof(ProjectorHost),
            nameof(QueuedClockStart),
            nameof(RemoteStart),
            nameof(ReviewHeadHost),
            nameof(RunItemRepairHost),
            nameof(SchedulerHost),
            nameof(ServeListenerCheck),
            nameof(SessionCollectorHost),
            nameof(SessionUsageHost),
            nameof(SourceSyncClockStart),
            nameof(SpendWarmHost),
            nameof(StayAwakeHost),
            nameof(TodoNoteWatch),
            nameof(ToolkitAdoptionHost),
            nameof(ToolkitRecoveryHost),
            nameof(WaitingNoticeHost),
            nameof(WorkflowResumeRecoveryHost),
            nameof(WorktreeSizeHost),
            nameof(WorktreeStateHost),
        ];
        Assert.Equal(expected, hosted.Select(static h => h.GetType().Name).Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_items_projection_folds_each_event_before_the_needs_you_projection()
    {
        using var provider = Compose().BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        _ = provider.GetRequiredService<TelemetryRuntime>();

        var order = provider.GetServices<IProjection>().Select(static p => p.GetType()).ToList();

        Assert.True(order.IndexOf(typeof(ItemsProjection)) is var items and >= 0 && order.IndexOf(typeof(NeedsYouProjection)) is var needs and >= 0 && items < needs,
            "NeedsYouProjection reads the item row's engine part, which ItemsProjection folds from the same event first");
    }

    [Fact, Trait("Lane", "unit")]
    public void Telemetry_is_composed_and_exports_nothing()
    {
        var services = Compose();
        using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        var runtime = provider.GetRequiredService<TelemetryRuntime>();

        Assert.False(runtime.IsExporting);
        _ = Assert.Single(services, d => d.ServiceType == typeof(ILoggerFactory));
        Assert.Same(runtime.LoggerFactory, provider.GetRequiredService<ILoggerFactory>());
    }

    [Fact, Trait("Lane", "unit")]
    public void The_log_level_comes_from_the_environment_Compose_is_given()
    {
        using var provider = Compose(logLevel: "warning").BuildServiceProvider(
            new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        _ = provider.GetRequiredService<TelemetryRuntime>();

        var logger = provider.GetRequiredService<ILogger<HostTests>>();

        Assert.False(logger.IsEnabled(LogLevel.Information));
        Assert.True(logger.IsEnabled(LogLevel.Warning));
    }

    private IServiceCollection Compose(string? logLevel = null)
        => Composition.Compose(
            new ServiceCollection(),
            name => name switch { "AW_STATE_DIR" => _stateRoot, "AW_LOG_LEVEL" => logLevel, _ => null },
            new FakeTimeProvider());

    // why: IdleReads takes the messages as an optional dependency, so without this registration the sweep ignores them and nothing else fails
    [Fact, Trait("Lane", "unit")]
    public void The_idle_sweep_reads_the_messages_that_the_delivery_records()
    {
        using var provider = Compose().BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        _ = provider.GetRequiredService<TelemetryRuntime>();
        var sent = new DateTimeOffset(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);
        using var delivery = provider.CreateScope();
        using var sweep = provider.CreateScope();

        delivery.ServiceProvider.GetRequiredService<CardWakeTurns>().Sent(A.FirstLaunchId, sent, sent);

        _ = Assert.IsType<CardWakeMessages>(sweep.ServiceProvider.GetService<ISessionMessages>());
        Assert.Equal(sent, sweep.ServiceProvider.GetRequiredService<IdleReads>().Read(A.FirstLaunchId, sent).Delivered);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Serve_start_seeds_the_queued_clock_so_a_profile_repo_counts_from_serve_start_and_a_later_one_from_its_first_read_3480()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 13, 12, 0, 0, TimeSpan.Zero));
        var live = SliceHarness.Profile();
        var profiles = new InMemoryProfiles { Live = live with { Profile = live.Profile with { Repos = [new RepoEntry("demo", "/work/demo")] } } };
        await using var provider = Compose().AddSindriServe().AddOptions().AddSingleton<TimeProvider>(clock)
            .AddSingleton<IApprovedProfile>(profiles).AddSingleton<IProfileSource>(profiles).BuildServiceProvider();
        _ = provider.GetRequiredService<TelemetryRuntime>();

        var start = Assert.Single(provider.GetServices<IHostedService>().OfType<QueuedClockStart>());   // the host resolves its hosted services as serve starts
        await start.StartAsync(TestContext.Current.CancellationToken);
        clock.Advance(TimeSpan.FromMinutes(31));

        var queued = provider.GetRequiredService<QueuedClock>();
        Assert.Equal((TimeSpan.FromMinutes(31), TimeSpan.Zero), (queued.For("demo", queued: true, clock.GetUtcNow()), queued.For("added", queued: true, clock.GetUtcNow())));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Serve_start_starts_the_source_look_clock_so_the_first_pass_limit_counts_from_serve_start_3832()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 21, 12, 0, 0, TimeSpan.Zero));
        await using var provider = Compose().AddSindriServe().AddOptions().AddSingleton<TimeProvider>(clock).BuildServiceProvider();
        _ = provider.GetRequiredService<TelemetryRuntime>();

        var start = Assert.Single(provider.GetServices<IHostedService>().OfType<SourceSyncClockStart>());   // the host resolves its hosted services as serve starts
        await start.StartAsync(TestContext.Current.CancellationToken);
        clock.Advance(TimeSpan.FromMinutes(15));

        Assert.Equal(TimeSpan.FromMinutes(15), provider.GetRequiredService<SourceSyncClock>().Running());
    }
}
