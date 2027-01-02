namespace Aw.Sindri.Core.Control;

/// <summary>The log that serve's own output goes to (port; 'logs/serve.log' in Sindri's home).</summary>
public interface IServeLog
{
    /// <summary>
    /// Once the log is over its size limit, keeps it as an old file and moves this process's output to a new one. A log that
    /// this process doesn't write to (serve in a terminal, or under a journal) is left alone.
    /// </summary>
    /// <returns>True when it moved to a new file.</returns>
    public bool Rotate();
}
