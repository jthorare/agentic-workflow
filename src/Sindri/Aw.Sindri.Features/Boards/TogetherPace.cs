using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Lets agents that come back together start a few at a time, and none while memory is low (issue 7063). It holds only the messages of that one button: any other start goes at once.
/// A message that is held is asked again by the delivery pass.
/// </summary>
/// <param name="room">Whether there is memory for one more agent.</param>
/// <param name="clock">The clock.</param>
[AwService(AwServiceLifetime.Singleton)]
internal sealed class TogetherPace(IMemoryRoom room, TimeProvider clock)
{
    /// <summary>The source of the messages that ask the agents back.</summary>
    internal const string Source = "together";

    /// <summary>How many start in one <see cref="_window"/>.</summary>
    internal const int AtOnce = 3;

    internal const string Turn = "Other agents come back first. This one follows by itself.";

    // why: a held message is asked again after 30 s, so the next few always find this window over
    private static readonly TimeSpan _window = TimeSpan.FromSeconds(25);

    private readonly Lock _gate = new();
    private readonly List<DateTimeOffset> _started = [];

    /// <summary>Whether the message is one of those the button sent.</summary>
    internal static bool Holds(string source) => string.Equals(source, Source, StringComparison.Ordinal);

    /// <summary>Takes a place for one start; else why it waits.</summary>
    internal async ValueTask<CardResumeHold?> Take(CancellationToken cancellationToken)
    {
        if (await room.Waits(cancellationToken).ConfigureAwait(false) is { } low)
        {
            return Hold(low);
        }

        lock (_gate)
        {
            var now = clock.GetUtcNow();
            _ = _started.RemoveAll(at => now - at >= _window);
            if (_started.Count >= AtOnce)
            {
                return Hold(Turn);
            }

            _started.Add(now);
            return null;
        }
    }

    private static CardResumeHold Hold(string note) => new(SindriErrors.LaunchSessionWait.With(note), note);
}
