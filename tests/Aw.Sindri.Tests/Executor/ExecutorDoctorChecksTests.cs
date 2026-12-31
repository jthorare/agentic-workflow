using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Host.Executor;
using Aw.Sindri.Tests.Graph.Blocks;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Executor;

/// <summary>Doctor's 'executor' row: is the gateway that setup registered with the agents running, and is it the version setup installed?</summary>
[Lane(TestLane.Integration)]
public sealed class ExecutorDoctorChecksTests : IDisposable
{
    private const string Password = "per-start-password";

    private readonly TempHome _home = new();

    public void Dispose() => _home.Dispose();

    [Fact]
    public async Task Without_the_marker_setup_writes_there_is_no_row()
    {
        await Registered("http://127.0.0.1:4312");

        Assert.Empty(await Checks(Answer(HttpStatusCode.Unauthorized, "2.0.0-beta.83")).Run(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_server_that_asks_for_a_sign_in_and_has_the_installed_version_is_ok()
    {
        await TurnedOn();
        await Registered("http://127.0.0.1:4312");

        var check = await Row(Answer(HttpStatusCode.Unauthorized, "2.0.0-beta.83"));

        Assert.Equal((CheckState.Ok, "http://127.0.0.1:4312 answers, version 2.0.0-beta.83", null), (check.State, check.Detail, check.Fix));
    }

    [Fact]
    public async Task Another_version_is_named_beside_the_installed_one()
    {
        await TurnedOn();
        await Registered("http://127.0.0.1:4312");

        var check = await Row(Answer(HttpStatusCode.Unauthorized, "2.0.0-beta.90"));

        Assert.Equal(CheckState.Warn, check.State);
        Assert.Equal("http://127.0.0.1:4312 runs version 2.0.0-beta.90, but setup installed 2.0.0-beta.83", check.Detail);
        Assert.Equal("aw-executor service restart", check.Fix);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not json")]
    [InlineData("""{"password":"per-start-password"}""")]
    [InlineData("""{"url":"http://example.test:4312","password":"per-start-password"}""")]
    public async Task Without_a_server_on_this_computer_nothing_is_asked_and_the_fix_starts_one(string? registration)
    {
        await TurnedOn();
        if (registration is not null)
        {
            await File.WriteAllTextAsync(Path.Combine(_home.Path, "server.json"), registration, TestContext.Current.CancellationToken);
        }

        var check = await Row(static _ => throw new InvalidOperationException("asked"));

        Assert.Equal((CheckState.Warn, "aw-executor service start"), (check.State, check.Fix));
        Assert.DoesNotContain(Password, check.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_empty_marker_of_the_older_gateway_points_at_setup()
    {
        await TurnedOn(marker: string.Empty);

        var check = await Row(static _ => throw new InvalidOperationException("asked"));

        Assert.Equal((CheckState.Warn, "./setup.sh"), (check.State, check.Fix));
    }

    [Fact]
    public async Task A_port_that_refuses_or_that_another_program_holds_is_a_warning()
    {
        await TurnedOn();
        await Registered("http://127.0.0.1:4312");

        var refused = await Row(static _ => throw new HttpRequestException("refused"));
        var other = await Row(Answer(HttpStatusCode.OK, build: null));

        Assert.Equal((CheckState.Warn, "aw-executor service start"), (refused.State, refused.Fix));
        Assert.Equal((CheckState.Warn, "http://127.0.0.1:4312 is answered by another program"), (other.State, other.Detail));
    }

    private static Func<HttpRequestMessage, HttpResponseMessage> Answer(HttpStatusCode status, string? build) => _ =>
    {
        var response = new HttpResponseMessage(status);
        if (build is not null)
        {
            response.Headers.Add("executor-build", build);
        }

        return response;
    };

    private async Task<DoctorCheck> Row(Func<HttpRequestMessage, HttpResponseMessage> answer)
    {
        var check = Assert.Single(await Checks(answer).Run(TestContext.Current.CancellationToken));
        Assert.Equal("executor", check.Name);
        return check;
    }

    private ExecutorDoctorChecks Checks(Func<HttpRequestMessage, HttpResponseMessage> answer) =>
        new(new ExecutorSettings(_home.Path, _home.Path), new HttpClient(new FlowFakes.ScriptedHandler(answer)));

    private async Task TurnedOn(string marker = "2.0.0-beta.83\n")
    {
        var path = new ExecutorSettings(_home.Path, _home.Path).MarkerPath;
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, marker, TestContext.Current.CancellationToken);
    }

    private Task Registered(string url) =>
        File.WriteAllTextAsync(Path.Combine(_home.Path, "server.json"), $$"""{"url":"{{url}}","pid":1,"password":"{{Password}}"}""", TestContext.Current.CancellationToken);
}
