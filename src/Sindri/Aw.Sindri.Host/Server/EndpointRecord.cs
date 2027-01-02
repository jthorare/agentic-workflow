using Aw.Kernel;
using Aw.Sindri.Core.Control;

namespace Aw.Sindri.Host.Server;

/// <summary>
/// Changes this process's own control.json while serve runs. The lease renewer writes its epoch and the Temporal watch its dev server, so a change is read and
/// written under one lock: neither writes back what the other just replaced.
/// </summary>
internal sealed class EndpointRecord(IEndpointFile endpoints) : IDisposable
{
    private readonly SemaphoreSlim _changing = new(1, 1);

    public void Dispose() => _changing.Dispose();

    /// <summary>Writes the record again with <paramref name="change"/>; a record that is missing or that another process wrote stays as it is.</summary>
    /// <param name="pid">This process.</param>
    /// <param name="change">Makes the new record from the current one.</param>
    /// <returns>Success, or why the record could not be read or written.</returns>
    public async ValueTask<Result<Unit>> Change(int pid, Func<ControlEndpoint, ControlEndpoint> change)
    {
        await _changing.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            var read = await endpoints.Read(CancellationToken.None).ConfigureAwait(false);
            return read.IsError ? read.Error
                : read.Value is { } endpoint && endpoint.Pid == pid ? await endpoints.Write(change(endpoint), CancellationToken.None).ConfigureAwait(false)
                : Unit.Value;
        }
        finally
        {
            _ = _changing.Release();
        }
    }
}
