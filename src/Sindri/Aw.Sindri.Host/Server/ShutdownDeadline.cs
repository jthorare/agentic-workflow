using System.Globalization;

namespace Aw.Sindri.Host.Server;

/// <summary>
/// The last resort of a stop (issue 7156): once armed, the process is ended after its budget if it is still there, with the exit code of the stop and the step it was on in the log.
/// It waits on a thread of its own, so a shutdown that holds the thread pool can't hold it too. Arm it only in serve's way out, once the record and the token are removed.
/// </summary>
/// <param name="budget">How long the rest of the stop may take.</param>
/// <param name="end">Ends the process with the given exit code.</param>
/// <param name="log">Where the reason goes.</param>
internal sealed class ShutdownDeadline(TimeSpan budget, Action<int> end, TextWriter log)
{
    private volatile string _step = string.Empty;

    /// <summary>Gets or sets the step the stop is on, for the log line.</summary>
    public string Step
    {
        get => _step;
        set => _step = value;
    }

    /// <summary>Starts the wait. The thread is a background one: a process that ends by itself takes it along.</summary>
    /// <param name="code">The exit code this stop would end with.</param>
    public void Arm(int code) => new Thread(() => Wait(code)) { IsBackground = true, Name = "sindri-shutdown-deadline" }.Start();

    private void Wait(int code)
    {
#pragma warning disable RS0030 // why: this wait must not need the thread pool or a timer, which a hung shutdown may hold
        Thread.Sleep(budget);
#pragma warning restore RS0030
        log.WriteLine(string.Create(CultureInfo.InvariantCulture, $"sindri: serve did not exit within {budget.TotalSeconds:0} s of stopping (still {Step}); ending the process (#7156)"));
        log.Flush();
        end(code);
    }
}
