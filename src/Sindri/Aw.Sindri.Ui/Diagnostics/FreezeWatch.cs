namespace Aw.Sindri.Ui.Diagnostics;

/// <summary>Notices when the screen's thread stops answering (issue 5742): every half second a second thread asks it to run one empty step.</summary>
/// <param name="post">Queues a step on the screen's thread.</param>
/// <param name="shown">Whether the window is shown; a hidden one isn't asked.</param>
/// <param name="where">The page and the last command, read on the screen's thread. Names from the app's own lists, never anything typed.</param>
/// <param name="write">Writes one line; called off the screen's thread.</param>
/// <param name="clock">The clock the lengths are measured on.</param>
internal sealed class FreezeWatch(Action<Action> post, Func<bool> shown, Func<(string Page, string? Command)> where, Action<string> write, TimeProvider clock) : IDisposable
{
    /// <summary>How often the screen's thread is asked, and the longest answer that is not a freeze.</summary>
    internal static readonly TimeSpan Every = TimeSpan.FromMilliseconds(500);

    public void Tick() => throw new NotSupportedException();

    public void Start() => throw new NotSupportedException();

    public void Dispose()
    {
    }
}
