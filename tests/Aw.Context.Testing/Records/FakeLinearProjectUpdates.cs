using Aw.Context.Core.Linear;
using Aw.Kernel;

namespace Aw.Context.Testing.Records;

/// <summary>The <see cref="ILinearProjectUpdates"/> over one scripted answer, counting the calls. A test sets <see cref="Answer"/> (updates, or an error to fail with).</summary>
public sealed class FakeLinearProjectUpdates : ILinearProjectUpdates
{
    private int _calls;

    /// <summary>What the read answers.</summary>
    public Result<IReadOnlyList<LinearProjectUpdateRow>> Answer { get; set; } = Array.Empty<LinearProjectUpdateRow>();

    /// <summary>True: the first read never answers until its token is cancelled (a tick's time cap); later reads answer as <see cref="Answer"/> does.</summary>
    public bool HangFirstRead { get; set; }

    /// <summary>Runs inside each read, before it answers: what happens while Linear is being asked.</summary>
    public Func<Task>? DuringRead { get; set; }

    /// <summary>How many times Linear was asked.</summary>
    public int Calls => Volatile.Read(ref _calls);

    /// <inheritdoc />
    public async ValueTask<Result<IReadOnlyList<LinearProjectUpdateRow>>> Fetch(LinearSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (Interlocked.Increment(ref _calls) == 1 && HangFirstRead)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }

        if (DuringRead is { } during)
        {
            await during();
        }

        return Answer;
    }
}
