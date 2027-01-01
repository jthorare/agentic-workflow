using System.Runtime.ExceptionServices;
using Aw.Kernel.Ids;
using Aw.Kernel.Services;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Auth;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.StartProcess;
using Aw.Sindri.Host;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Server;
using Aw.Sindri.Tests.Views;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.ApiGoldens;

/// <summary>
/// A control plane whose answers are byte-stable, for the API goldens (UI spec E-17, plan P1 unit E): real adapters in a
/// temp home with a fixed profile, a <see cref="FakeTimeProvider"/> at <see cref="KnownInstants.Epoch"/>, sequential ids,
/// a fixed pid, the lease held (StartProcess under service:host) and a fixed human token held, on loopback through the
/// pipeline Program runs (the wiring of CliEndToEndTests). Each scenario starts its own, so no golden depends on the
/// order the scenarios run in.
/// </summary>
public sealed class GoldenHost : IAsyncDisposable
{
    /// <summary>The pid the fake process probe reports for this process.</summary>
    public const int Pid = 4242;

    /// <summary>The profile every golden host starts with: one scheduled service, so status lists it.</summary>
    public const string ProfileYaml = "schemaVersion: 1\nuser: golden\nservices:\n  heartbeat: { every: 5s }\n";

    private readonly TempHome? _ownHome;
    private readonly List<IDisposable> _owned = [];
    private readonly List<IAsyncDisposable> _running = [];
    private readonly TempHome? _elsewhere;
    private WebApplication? _app;
    private bool _stopped;

    private readonly string _profileYaml;
    private readonly IReadOnlyDictionary<string, string>? _environment;
    private readonly Action<IServiceCollection>? _extra;
    private readonly Action<WebApplication>? _map;
    private readonly SequentialIdGenerator _ids;

    private GoldenHost(bool temporary, string profileYaml, IReadOnlyDictionary<string, string>? environment, Action<IServiceCollection>? extra, Action<WebApplication>? map, string? home, uint idScope)
    {
        _ids = new SequentialIdGenerator(idScope);
        _ownHome = home is null ? new TempHome() : null;
        Home = home ?? _ownHome!.Path;   // why: _ownHome is set on the line above whenever home is null
        _map = map;
        _elsewhere = temporary ? null : new TempHome();
        _profileYaml = profileYaml;
        _environment = environment;
        _extra = extra;
    }

    /// <summary>The token the host holds.</summary>
    public HumanToken Token { get; } = new("golden-human-token");

    /// <summary>The temp home (normalized to '&lt;home&gt;' in the goldens).</summary>
    public string Home { get; }

    /// <summary>The self-heal drafts folder the host reads, inside its home: never the box's own '$AW_STATE_DIR/self-heal/drafts', whose drafts would show in every status golden (#5152).</summary>
    public string SelfHealDrafts => Path.Combine(Home, "state", "self-heal", "drafts");

    /// <summary>A client on the host's loopback address.</summary>
    public HttpClient Http { get; private set; } = new();

    /// <summary>The host's clock now.</summary>
    /// <returns>The instant.</returns>
    public DateTimeOffset Now() => App.Services.GetRequiredService<TimeProvider>().GetUtcNow();

    /// <summary>The running host.</summary>
    public WebApplication App => _app ?? throw new InvalidOperationException("the host isn't started");

    /// <summary>Starts a host. <paramref name="temporary"/> false points TMPDIR and AW_STATE_DIR away from its home, so the prover label is refused.</summary>
    /// <param name="temporary">Whether the home counts as temporary (honours the prover label).</param>
    /// <param name="ct">Cancellation.</param>
    /// <param name="profileYaml">The live profile it starts with (<see cref="ProfileYaml"/> unless a test needs another).</param>
    /// <param name="environment">More environment variables the host reads (fixture secrets behind 'env:' pointers), or null.</param>
    /// <param name="extra">More service replacements, after the fixed ones (a test's log sink).</param>
    /// <param name="map">More routes, mapped after the product's (a test-only route; never part of the production host), or null.</param>
    /// <param name="idScope">The scope of the sequential ids; a second host on one home (a restart) takes another, so its ids don't repeat the first one's.</param>
    /// <param name="home">An existing home to start on (a restart: a second host on the first one's home, which the caller removes), or null for a fresh temp home.</param>
    /// <returns>The started host.</returns>
    public static async Task<GoldenHost> Start(bool temporary, CancellationToken ct, string profileYaml = ProfileYaml,
        IReadOnlyDictionary<string, string>? environment = null, Action<IServiceCollection>? extra = null, Action<WebApplication>? map = null, string? home = null, uint idScope = 0)
    {
        var host = new GoldenHost(temporary, profileYaml, environment, extra, map, home, idScope);
        try
        {
            await host.Run(ct);
            return host;
        }
        catch
        {
            await host.DisposeAsync();
            throw;
        }
    }

    /// <summary>Hands the host something to dispose after it stops (a fixture repo the profile maps).</summary>
    /// <param name="resource">The resource.</param>
    public void Own(IDisposable resource) => _owned.Add(resource);

    /// <summary>Hands the host a background task that calls into it and writes under the home (a views pump): it is stopped after the host, and waited for before the home is deleted.</summary>
    /// <param name="resource">The resource.</param>
    public void Own(IAsyncDisposable resource) => _running.Add(resource);

    /// <summary>The live profile's hash.</summary>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The hash.</returns>
    public async Task<ProfileHash> LiveHash(CancellationToken ct) =>
        (await App.Services.GetRequiredService<IProfileSource>().Load(ct)).Value.Hash;

    public async ValueTask DisposeAsync()
    {
        Http.Dispose();
        var errors = new List<Exception>();

        // why: every step is best effort and the file cleanup sits last, so one throw (a StopAsync that times out) cannot leave the fixture dirs behind (#3262)
        if (_app is not null && !_stopped)
        {
            _stopped = true;   // a second dispose (a test's finally) must not reach the disposed container
            await Try(async () =>
            {
                // why: an open event stream ends only on the shutdown signal (serve's stop path trips it); without it StopAsync waits out the 30 s host shutdown timeout (#1546)
                _app.Services.GetService<IShutdown>()?.Request();
                await _app.StopAsync(CancellationToken.None);
            }, errors);
            await Try(async () => await _app.DisposeAsync(), errors);
        }

        // why: a background task (the views pump) writes under the home, so it is stopped and waited for before the recursive delete, which a late file fails (#1414)
        foreach (var running in _running)
        {
            await Try(async () => await running.DisposeAsync(), errors);
        }

        _running.Clear();   // a second dispose (a test's finally) must not stop them again
        foreach (var owned in _owned)
        {
            await Try(() => { owned.Dispose(); return Task.CompletedTask; }, errors);
        }

        _owned.Clear();
        await Try(() => { _ownHome?.Dispose(); return Task.CompletedTask; }, errors);
        await Try(() => { _elsewhere?.Dispose(); return Task.CompletedTask; }, errors);
        Rethrow(errors);
    }

    private static void Rethrow(List<Exception> errors)
    {
        if (errors.Count == 1)
        {
            ExceptionDispatchInfo.Capture(errors[0]).Throw();
        }

        if (errors.Count > 1)
        {
            throw new AggregateException(errors);
        }
    }

    private static async Task Try(Func<Task> step, List<Exception> errors)
    {
        try
        {
            await step();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            errors.Add(e);
        }
    }

    private async Task Run(CancellationToken ct)
    {
        _ = Directory.CreateDirectory(Path.Combine(Home, "profile"));
        await File.WriteAllTextAsync(Path.Combine(Home, "profile", "profile.yaml"), _profileYaml, ct);
        // why: the real serve has opened the remote port before anything can ask for a pair code; no test host binds one
        var remote = new FakeRemoteListener();
        _ = await remote.Open(ct);
        var app = LoopbackBinding.Build([], Environment, new FakeTimeProvider(KnownInstants.Epoch), services =>
        {
            // why: the dense leg of a context query embeds the query through Ollama on 127.0.0.1:11434; a box without it reports 'records-dense' degraded (CI), a box with it does not, so every golden would depend on the machine; a test that needs the model down sets Failure on a fake of its own in 'extra'
            _ = services.Replace(ServiceDescriptor.Singleton<Context.Core.Vectors.IQueryEmbedder>(new Context.Testing.Vectors.FakeQueryEmbedder()));
            // why: JevReviewGuideClassifier reads Judge's config and shells out to Keychain / calls TypeSafe API; goldens stay offline and deterministic
            _ = services.Replace(ServiceDescriptor.Singleton<Core.Reviews.IReviewGuideClassifier>(new FakeReviewGuideClassifier()));
            _ = services.Replace(ServiceDescriptor.Singleton<Core.Health.ISelfHealDrafts>(new Infrastructure.Health.FileSelfHealDrafts(SelfHealDrafts)));
            _ = services.Replace(ServiceDescriptor.Singleton<Core.Remote.IRemoteListener>(remote));
            // why: the answer's 'sleep' comes from this computer's power and tools, so a golden would depend on the machine (and serve would start a real inhibitor)
            _ = services.Replace(ServiceDescriptor.Singleton<Host.Remote.ISleepGuard>(new NoSleepTool()));
            // why: the real one stats this computer's ~/.claude/projects, so a fixture's agent would have a conversation on one machine and none on another
            _ = services.Replace(ServiceDescriptor.Singleton<Core.Sessions.ITranscripts>(new FakeTranscripts()));
            // why: the real one shells out to `docker ps` / `docker volume ls` with a 60 s timeout; a hung or dirty Docker daemon on this box would stall doctor or leak host leftovers into goldens
            _ = services.Replace(ServiceDescriptor.Singleton<Core.Leftovers.IPurgeDocker>(new NoPurgeDocker()));
            _extra?.Invoke(services);
            _ = services.Replace(ServiceDescriptor.Singleton<IIdGenerator>(_ids));
            _ = services.Replace(ServiceDescriptor.Singleton<IProcessProbe>(new FakeProcessProbe(Pid)));
            NoTemporal.Use(services);   // the Temporal side is faked: the goldens are about the API
        });
        _app = app;
        _ = Pipeline.Configure(app);
        _map?.Invoke(app);
        using (app.Services.GetRequiredService<ICallerContextAccessor>().EnterService("host"))   // as serve starts it
        {
            await using var scope = app.Services.CreateAsyncScope();
            _ = (await scope.ServiceProvider.GetRequiredService<IService<StartProcessRequest, StartProcessResponse>>()
                .Handle(new StartProcessRequest(), ct)).Value;
        }

        app.Services.GetRequiredService<HeldHumanToken>().Hold(Token);
        FirstPass.Publish(app.Services);   // no projector pass runs in a golden host: it starts from a finished first one
        await app.StartAsync(ct);
        Http = new HttpClient { BaseAddress = new Uri(app.Urls.First()), Timeout = TimeSpan.FromSeconds(10) };
    }

    private string? Environment(string name) => name switch
    {
        "AW_SINDRI_HOME" => Home,
        "HOME" => Path.Combine(Home, "provider-home"),            // doctor's provider files: never the real ones
        "AW_SINDRI_CLAUDE_BIN" => Path.Combine(Home, "no-claude"),  // mcp register --apply: never the real claude
        "TMPDIR" when _elsewhere is not null => Path.Combine(_elsewhere.Path, "tmp"),
        "AW_STATE_DIR" when _elsewhere is not null => Path.Combine(_elsewhere.Path, "state"),
        _ => _environment is not null && _environment.TryGetValue(name, out var value) ? value : null,
    };

    // on mains power, with no tool to hold sleep off
    private sealed class NoSleepTool : Host.Remote.ISleepGuard
    {
        public bool CanHold => false;

        public ValueTask<bool> OnPower(CancellationToken cancellationToken) => ValueTask.FromResult(true);

        public Host.Remote.ISleepHold? Hold() => null;
    }

    // no Docker daemon consulted in goldens
    private sealed class NoPurgeDocker : Core.Leftovers.IPurgeDocker
    {
        public Kernel.Result<IReadOnlyList<string>> ContainersOf(string project) => Array.Empty<string>();

        public Kernel.Result<IReadOnlyList<string>> VolumesOf(string project) => Array.Empty<string>();

        public Kernel.Result<Kernel.Unit> RemoveContainers(IReadOnlyList<string> names) => Kernel.Results.Ok();

        public Kernel.Result<Kernel.Unit> RemoveVolumes(IReadOnlyList<string> names) => Kernel.Results.Ok();
    }
}
