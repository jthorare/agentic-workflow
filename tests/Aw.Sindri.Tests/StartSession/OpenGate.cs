namespace Aw.Sindri.Tests.StartSession;

internal sealed class OpenGate : Core.Commands.ICommandGate
{
    /// <summary>True answers as a gate another command holds: no hold.</summary>
    public bool Busy { get; set; }

    public ValueTask<IDisposable?> Enter(CancellationToken cancellationToken) => ValueTask.FromResult<IDisposable?>(Busy ? null : new Hold());

    private sealed class Hold : IDisposable
    {
        public void Dispose()
        {
        }
    }
}
