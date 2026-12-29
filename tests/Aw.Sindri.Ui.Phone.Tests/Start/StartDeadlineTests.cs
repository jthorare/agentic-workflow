using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Start;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Start;

/// <summary>A start that passes the call's time limit, through the phone's own client: it rewords what reached nothing.</summary>
[Lane(TestLane.Unit)]
public sealed class StartDeadlineTests
{
    [Fact]
    public async Task A_start_that_passes_the_time_limit_may_still_be_starting()
    {
        using var silent = new Silent();
        using var http = new HttpClient(silent) { Timeout = Timeout.InfiniteTimeSpan };
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var api = RemoteSindri.Client(http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, clock, static () => "studio-mac");
        var choices = new AgentLastStartView("api", "codex", [new("api", Onboarded: true)], [new("codex", "Codex", Installed: true, SignedIn: true)]);
        var form = new StartViewModel(new StartPorts(
            static () => "studio-mac",
            _ => Task.FromResult<Result<AgentLastStartView>>(choices),
            request => api.Start(RemoteSindri.Address(5000), request, CancellationToken.None),
            static () => "actid0001",
            KeptPrompt.InMemory(),
            static () => new TaskCompletionSource().Task,   // the form's own patience is not what is tested
            clock,
            static (_, _) => { }));
        form.Reload.Execute(parameter: null);
        var answered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        form.PropertyChanged += (_, change) =>
        {
            if (string.Equals(change.PropertyName, nameof(StartViewModel.CanForget), StringComparison.Ordinal) && !form.IsStarting)
            {
                _ = answered.TrySetResult();
            }
        };

        form.Go.Execute(parameter: null);
        clock.Advance(SindriApiClient.CallTimeout);
        await answered.Task.WaitAsync(TestContext.Current.CancellationToken);

        Assert.Equal(("It may still be starting.", "Check again"), (form.Status, form.ButtonLabel));
    }

    private sealed class Silent : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
            throw new InvalidOperationException("unreachable");
        }
    }
}
