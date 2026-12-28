using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Features.RunDoctor;

namespace Aw.Sindri.Host.Commands;

/// <summary>What a person sees while 'sindri doctor' runs: each row as it comes, and a line that names the checks still going when no row comes (issue 6585).</summary>
internal sealed class DoctorScreen : IDisposable
{
    /// <summary>How long no row comes before the first line about the wait.</summary>
    internal static readonly TimeSpan Quiet = TimeSpan.FromSeconds(5);

    /// <summary>The time between two such lines while still no row comes.</summary>
    internal static readonly TimeSpan Again = TimeSpan.FromSeconds(10);

    private readonly Lock _gate = new();
    private readonly Output _output;
    private readonly RunningChecks _running;
    private readonly ITimer _timer;
    private bool _ended;

    /// <summary>Initializes a new instance of the <see cref="DoctorScreen"/> class, and starts to count the wait.</summary>
    /// <param name="output">Writes to the terminal.</param>
    /// <param name="running">The checks that run.</param>
    /// <param name="clock">Times the wait.</param>
    internal DoctorScreen(Output output, RunningChecks running, TimeProvider clock)
    {
        _output = output;
        _running = running;
        _timer = clock.CreateTimer(_ => StillGoing(), state: null, Quiet, Again);
    }

    /// <summary>Prints a row and starts to count the wait again.</summary>
    /// <param name="check">The row.</param>
    internal void Row(DoctorCheck check)
    {
        lock (_gate)
        {
            _output.Out.Write(DoctorText.Line(check));
            _output.Out.Flush();
            _ = _timer.Change(Quiet, Again);
        }
    }

    /// <summary>Ends the wait: no line comes after it.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            _ended = true;
        }

        _timer.Dispose();
    }

    // why: it runs on a timer's thread, so the line comes even while a check blocks the thread of the pass; the lock keeps it out of the middle of a row
    private void StillGoing()
    {
        lock (_gate)
        {
            var checks = _running.Now();
            if (_ended || checks.Count == 0)
            {
                return;
            }

            try
            {
                _output.Out.Write(DoctorText.StillGoing(checks));
                _output.Out.Flush();
            }
            catch (IOException)
            {
                _ended = true;   // why: the terminal is gone; an error on a timer's thread would end the process
            }
        }
    }
}
