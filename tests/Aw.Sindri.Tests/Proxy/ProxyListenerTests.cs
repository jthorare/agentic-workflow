using System.Net;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Server;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Aw.Sindri.Tests.Proxy;

public sealed class ProxyListenerTests
{
    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task Serve_rejects_get_before_authenticating_post_on_the_same_inference_path()
    {
        var ct = TestContext.Current.CancellationToken;
        using var home = new TempHome();
        var started = new TaskCompletionSource<Probe>(TaskCreationOptions.RunContinuationsAsynchronously);
        var serve = ServeCommand.Run(name => name switch
        {
            "AW_SINDRI_HOME" => home.Path,
            "AW_SINDRI_PORT" => "0",
            "AW_SINDRI_PROXY_ANTHROPIC" => "keychain:sindri-connection/anthropic.work",
            "AW_SINDRI_PROXY_DAILY_USD" => "10",
            _ => null,
        }, TimeProvider.System, TextWriter.Null,
            NoTemporal.And(services => services.AddHostedService(sp =>
                new Probe(sp.GetRequiredService<LauncherOptions>(), sp.GetRequiredService<IHostApplicationLifetime>(), started))));

        Assert.Same(started.Task, await Task.WhenAny(started.Task, serve).WaitAsync(ct));
        var probe = await started.Task;
        try
        {
            var port = Assert.NotNull(probe.Options.ProxyPort("anthropic"));
            var uri = new Uri(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"http://127.0.0.1:{port}/sindri/proxy/LCH-00000000000000000000000000000001/bad/anthropic/v1/messages"));
            using var client = new HttpClient();
            using var get = await client.GetAsync(uri, ct);
            Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
            using var post = await client.PostAsync(uri, content: null, ct);
            Assert.Equal(HttpStatusCode.Forbidden, post.StatusCode);
            Assert.Contains("SND-AUTH-003", await post.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        }
        finally
        {
            probe.Lifetime.StopApplication();
            Assert.Equal(0, await serve.WaitAsync(ct));
        }
    }

    [Theory(Timeout = 30_000), Trait("Lane", "integration")]
    [InlineData("keychain:sindri-connection/anthropic.work", null)]
    [InlineData("not-a-pointer", "10")]
    public async Task Serve_refuses_a_bad_proxy_setting_with_its_code(string connection, string? cap)
    {
        using var home = new TempHome();
        await using var error = new StringWriter();

        var exit = await ServeCommand.Run(name => name switch
        {
            "AW_SINDRI_HOME" => home.Path,
            "AW_SINDRI_PORT" => "0",
            "AW_SINDRI_PROXY_ANTHROPIC" => connection,
            "AW_SINDRI_PROXY_DAILY_USD" => cap,
            _ => null,
        }, TimeProvider.System, error, NoTemporal.And(_ => { })).WaitAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, exit);
        Assert.StartsWith("SND-QUOTA-002", error.ToString(), StringComparison.Ordinal);
    }

    private sealed class Probe(LauncherOptions options, IHostApplicationLifetime lifetime, TaskCompletionSource<Probe> started) : IHostedService
    {
        internal LauncherOptions Options { get; } = options;
        internal IHostApplicationLifetime Lifetime { get; } = lifetime;

        public Task StartAsync(CancellationToken cancellationToken)
        {
            _ = Lifetime.ApplicationStarted.Register(() => started.SetResult(this));
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
