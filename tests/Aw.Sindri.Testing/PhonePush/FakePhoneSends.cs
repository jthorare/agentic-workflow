using Aw.Sindri.Core.PhonePush;

namespace Aw.Sindri.Testing.PhonePush;

/// <summary>An <see cref="IPhoneSends"/> with nothing on its way, for tests of what only has to call it.</summary>
public sealed class FakePhoneSends : IPhoneSends
{
    /// <summary>Records new requests for review.</summary>
    public ICollection<(string Repo, int Number)> Reviews { get; } = [];

    /// <summary>Records the targets of new Mate questions.</summary>
    public ICollection<string> Questions { get; } = [];

    /// <inheritdoc/>
    public ValueTask TellPrReady(string repo, int number, string title, string summary, CancellationToken cancellationToken)
    {
        Reviews.Add((repo, number));
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc/>
    public ValueTask TellMateWaiting(string target, string title, string summary, CancellationToken cancellationToken)
    {
        Questions.Add(target);
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc/>
    public ValueTask TellWidgetRefresh(CancellationToken cancellationToken) => ValueTask.CompletedTask;

    /// <inheritdoc/>
    public ValueTask Refresh(CancellationToken cancellationToken) => ValueTask.CompletedTask;

    /// <inheritdoc/>
    public Task StopAll(CancellationToken cancellationToken) => Task.CompletedTask;
}
