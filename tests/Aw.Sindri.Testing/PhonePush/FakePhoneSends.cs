using Aw.Sindri.Core.PhonePush;

namespace Aw.Sindri.Testing.PhonePush;

/// <summary>An <see cref="IPhoneSends"/> with nothing on its way, for tests of what only has to call it.</summary>
public sealed class FakePhoneSends : IPhoneSends
{
    /// <inheritdoc/>
    public ValueTask Refresh(CancellationToken cancellationToken) => ValueTask.CompletedTask;

    /// <inheritdoc/>
    public Task StopAll(CancellationToken cancellationToken) => Task.CompletedTask;
}
