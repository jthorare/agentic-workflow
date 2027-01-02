using Aw.Sindri.Client;
using Aw.Sindri.Cli.Commands;
using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Features.RunDoctor;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Commands;

/// <summary>A person who waits for 'sindri doctor' reads which checks are still going; a pipe and --json get no such line (issue 6585).</summary>
[Lane(TestLane.Unit)]
public sealed class DoctorWaitTests : IDisposable
{
    private const string MapRow = "ok    context:map       ok\n";

    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly StringWriter _out = new();

    public void Dispose() => _out.Dispose();

    [Fact]
    public async Task A_person_reads_which_check_is_still_going_and_for_how_long()
    {
        await Doctor(json: false, terminal: true, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10));

        Assert.Equal("still going: context:map 5 s\nstill going: context:map 15 s\n" + MapRow, _out.ToString());
    }

    [Fact]
    public async Task A_quick_pass_prints_only_its_rows()
    {
        await Doctor(json: false, terminal: true, TimeSpan.FromSeconds(4));

        Assert.Equal(MapRow, _out.ToString());
    }

    [Fact]
    public async Task A_pipe_gets_only_the_rows()
    {
        await Doctor(json: false, terminal: false, TimeSpan.FromMinutes(1));

        Assert.Equal(MapRow, _out.ToString());
    }

    [Fact]
    public async Task Json_stays_one_document_also_on_a_terminal()
    {
        await Doctor(json: true, terminal: true, TimeSpan.FromMinutes(1));

        using var document = JsonDocument.Parse(_out.ToString());
        Assert.Equal("context:map", document.RootElement.GetProperty("checks")[0].GetProperty("name").GetString());
    }

    [Fact]
    public void A_row_starts_the_count_again_and_no_line_comes_after_the_end()
    {
        var running = new RunningChecks(_clock);
        using var check = running.Begin("sandbox");
        using (var screen = new DoctorScreen(To(_out), running, _clock))
        {
            _clock.Advance(TimeSpan.FromSeconds(4));
            screen.Row(new DoctorCheck("context:map", CheckState.Ok, "ok", Fix: null));
            _clock.Advance(TimeSpan.FromSeconds(4));
            Assert.Equal(MapRow, _out.ToString());
            _clock.Advance(TimeSpan.FromSeconds(1));
            Assert.Equal(MapRow + "still going: sandbox 9 s\n", _out.ToString());
        }

        _clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(MapRow + "still going: sandbox 9 s\n", _out.ToString());
    }

    [Fact]
    public void Nothing_is_said_while_no_check_runs()
    {
        using var screen = new DoctorScreen(To(_out), new RunningChecks(_clock), _clock);

        _clock.Advance(TimeSpan.FromMinutes(1));

        Assert.Empty(_out.ToString());
    }

    [Fact]
    public void A_terminal_that_is_gone_does_not_end_the_command()
    {
        var running = new RunningChecks(_clock);
        using var check = running.Begin("sandbox");
        using var gone = new GoneTerminal();
        using var screen = new DoctorScreen(To(gone), running, _clock);

        _clock.Advance(TimeSpan.FromMinutes(1));

        Assert.Equal(1, gone.Tries);
    }

    private static Output To(TextWriter terminal) => new(terminal, TextWriter.Null, SliceHarness.Json);

    private async Task Doctor(bool json, bool terminal, params TimeSpan[] waits)
    {
        await using var services = new ServiceCollection()
            .AddSingleton<TimeProvider>(_clock)
            .AddSingleton<IService<RunDoctorRequest, RunDoctorResponse>>(new SlowMap(_clock, waits))
            .BuildServiceProvider();
        var probe = new FakeControlPlaneProbe();
        using var client = new ControlPlaneClient(probe, SliceHarness.Json);

        var code = await new LocalVerbs(To(_out), services, stdoutIsTerminal: () => terminal).Doctor(json, TestContext.Current.CancellationToken);

        Assert.Equal(0, code);
    }

    private sealed class SlowMap(FakeTimeProvider clock, TimeSpan[] waits) : IService<RunDoctorRequest, RunDoctorResponse>
    {
        public ValueTask<Result<RunDoctorResponse>> Handle(RunDoctorRequest request, CancellationToken cancellationToken)
        {
            var row = new DoctorCheck("context:map", CheckState.Ok, "ok", Fix: null);
            using (request.Running?.Begin(row.Name))
            {
                foreach (var wait in waits)
                {
                    clock.Advance(wait);
                }
            }

            request.OnRow?.Invoke(row);
            return ValueTask.FromResult<Result<RunDoctorResponse>>(new RunDoctorResponse([row], 0));
        }
    }

    private sealed class GoneTerminal : StringWriter
    {
        public int Tries { get; private set; }

        public override void Write(string? value)
        {
            Tries++;
            throw new IOException("the terminal is gone");
        }
    }
}
