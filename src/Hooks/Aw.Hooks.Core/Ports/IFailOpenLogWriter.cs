using Aw.Hooks.Core.Model;

namespace Aw.Hooks.Core.Ports;

/// <summary>Appends allowlisted zero-payload fail-open rows to 'logs/failopen.log' without ever throwing.</summary>
public interface IFailOpenLogWriter
{
    /// <summary>Writes one allowlisted fail-open record and optionally leaves a watchdog marker.</summary>
    /// <param name="record">The fail-open record.</param>
    public void Write(FailOpenRecord record);
}
