using Aw.Sindri.Tests.Commands;
using Aw.Sindri.Client.Adapters;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Auth;
using Aw.Sindri.Infrastructure.Control;
using Aw.Sindri.Infrastructure.Workflows.DevServer;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Workflows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.Server;

/// <summary>'sindri serve' with the real Temporal dev server and the real worker, whose server dies under it (issue 7652).</summary>
public sealed class ServeTemporalRestartTests : IDisposable
{
    private readonly TempHome _home = new();
    private readonly ListLoggerFactory _logs = new();

    public void Dispose()
    {
        _logs.Dispose();
        _home.Dispose();
    }

    private SindriSettings Settings => new(_home.Path, Path.Combine(_home.Path, "profile", "profile.yaml"));

    private Func<string, string?> Environment => n => n switch { "AW_SINDRI_HOME" => _home.Path, "AW_SINDRI_PORT" => "0", _ => null };

    [Fact(Timeout = 120_000), Trait("Lane", "integration")]
    public async Task A_dev_server_that_dies_under_serve_is_started_again_and_the_worker_polls_the_new_one()
    {
        var ct = TestContext.Current.CancellationToken;
        var temporal = new DevServerTemporal(new TemporalSettings(_home.Path, PinnedTemporal.Path()), new TemporalDevServer(ChildEnvironment.Start));
        var serve = ServeCommand.Run(Environment, TimeProvider.System, TextWriter.Null, services =>
        {
            _ = services.Replace(ServiceDescriptor.Singleton<ITemporalServer>(temporal));
            _ = services.Replace(ServiceDescriptor.Singleton<ILoggerFactory>(_logs));
        });
        try
        {
            var first = (await Recorded(static e => e.Temporal is not null, ct)).Temporal!;   // why: the wait is for a record that has one
            await Polls(first, ct);

            DevServerProcesses.Signal(ChildEnvironment.Start, first.Pid, "KILL");
            var second = (await Recorded(e => e.Temporal is { } now && now.Pid != first.Pid, ct)).Temporal!;   // why: as above
            await Polls(second, ct);

            // why: one warning per outage, not one per refused poll
            _ = Assert.Single(_logs.Logger.Lines, static l => l.Contains("starting it again", StringComparison.Ordinal));
        }
        finally
        {
            var token = (await new FileHumanToken(Settings.Paths()).Read(CancellationToken.None)).Value;
            if (token is not null && (await new FileEndpoint(Settings.Paths(), SliceHarness.Json).Read(CancellationToken.None)).Value is { } endpoint)
            {
                using var http = new HttpClient { BaseAddress = endpoint.Url, Timeout = TimeSpan.FromSeconds(30) };
                using var request = Post("/sindri/stop", json: null, Human(token.Value));
                using var stop = await http.SendAsync(request, CancellationToken.None);
            }

            _ = await serve.WaitAsync(TimeSpan.FromSeconds(30), CancellationToken.None);
            _ = await temporal.Stop(CancellationToken.None);   // a red run leaves no dev server of its own behind
        }

        Assert.Empty(new TemporalDevServer(ChildEnvironment.Start).Find(_home.Path));
    }

    private async Task Polls(TemporalEndpoint endpoint, CancellationToken ct)
    {
        var line = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"on 127.0.0.1:{endpoint.Port}");
        bool Logged() => _logs.Logger.Lines.Any(l => l.Contains("worker polls", StringComparison.Ordinal) && l.Contains(line, StringComparison.Ordinal));
        await Until(() => Task.FromResult(Logged()), "no worker polls " + line, ct);
    }

    private async Task<ControlEndpoint> Recorded(Func<ControlEndpoint, bool> wanted, CancellationToken ct)
    {
        var file = new FileEndpoint(Settings.Paths(), SliceHarness.Json);
        ControlEndpoint? found = null;
        await Until(async () => (found = (await file.Read(ct)).Value) is { } read && wanted(read), "control.json never named the wanted dev server", ct);
        return found!;   // why: Until returns only once it was read
    }

    private async Task Until(Func<Task<bool>> met, string problem, CancellationToken ct)
    {
        for (var waited = 0; !await met(); waited += 50)
        {
            Assert.True(waited < 40_000, $"{problem}; serve logged:\n{string.Join('\n', _logs.Logger.Lines)}");
            await Task.Delay(50, ct);
        }
    }
}
