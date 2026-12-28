using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Aw.Sindri.Tests.Server;

/// <summary>A serve that can't start stops the hosted services it started, so nothing goes on writing into the home after it returned (#6949).</summary>
public sealed class FailedStartTests : IDisposable
{
    private readonly TempHome _home = new();

    public void Dispose() => _home.Dispose();

    private const int Deadline = 30_000;

    [Fact(Timeout = Deadline), Trait("Lane", "integration")]
    public async Task A_serve_on_a_taken_port_stops_what_it_started()
    {
        using var taken = new TcpListener(IPAddress.Loopback, 0);
        taken.Start();
        var port = ((IPEndPoint)taken.LocalEndpoint).Port.ToString(CultureInfo.InvariantCulture);
        var probe = new Probe();

        var (code, _) = await Serve(port, services => services.AddSingleton<IHostedService>(probe)).WaitAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, code);
        Assert.True(probe.Started);
        Assert.True(probe.Stopped);
    }

    [Fact(Timeout = Deadline), Trait("Lane", "integration")]
    public async Task A_serve_whose_service_refuses_to_start_stops_the_host()
    {
        var probe = new Probe();

        var (code, _) = await Serve("0", services => services.AddSingleton<IHostedService>(probe).AddHostedService<FailsToStart>()).WaitAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, code);
        Assert.True(probe.Stopped);
    }

    [Fact(Timeout = Deadline), Trait("Lane", "integration")]
    public async Task A_stop_that_fails_after_a_failed_start_keeps_the_exit_code_and_the_message()
    {
        var probe = new Probe { FailsToStop = true };

        var (code, error) = await Serve("0", services => services.AddSingleton<IHostedService>(probe).AddHostedService<FailsToStart>()).WaitAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, code);
        Assert.StartsWith("SND-API-003 serve couldn't start listening: ", error, StringComparison.Ordinal);
        Assert.Contains("the probe won't stop", error, StringComparison.Ordinal);
    }

    private async Task<(int Code, string Error)> Serve(string port, Action<IServiceCollection> more)
    {
        var error = new StringWriter();
        var code = await ServeCommand.Run(n => n switch { "AW_SINDRI_HOME" => _home.Path, "AW_SINDRI_PORT" => port, _ => null }, TimeProvider.System, error, NoTemporal.And(more))
            .WaitAsync(TestContext.Current.CancellationToken);
        return (code, error.ToString());
    }

    private sealed class Probe : IHostedService
    {
        public bool Started { get; private set; }

        public bool Stopped { get; private set; }

        public bool FailsToStop { get; init; }

        public Task StartAsync(CancellationToken cancellationToken)
        {
            Started = true;
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            Stopped = true;
            return FailsToStop ? Task.FromException(new InvalidOperationException("the probe won't stop")) : Task.CompletedTask;
        }
    }
}
