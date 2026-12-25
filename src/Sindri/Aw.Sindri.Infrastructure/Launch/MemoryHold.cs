using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// The memory brake (L31, #6342): a start by a workflow waits while the computer is low on memory. It is no limit on agents: with memory enough, any number start at once. Starts that did
/// wait go one at a time, oldest first, and the next one reads the memory again only <see cref="Growth"/> later: an agent just started holds little of what it will take, so ten waiting
/// starts would otherwise all see the same free memory.
/// </summary>
/// <param name="available">The available memory in bytes, or null when it can't be read (nothing is held then).</param>
/// <param name="needed">The least memory a start needs; 0 turns the brake off.</param>
/// <param name="time">The clock.</param>
internal sealed class MemoryHold(Func<CancellationToken, ValueTask<long?>> available, Func<CancellationToken, ValueTask<long>> needed, TimeProvider time)
{
    // why: an agent reads its repo and starts its tools in the first minute; that is when its memory shows
    private static readonly TimeSpan Growth = TimeSpan.FromSeconds(60);

    // why: a waiting start asks every 30 s; one that has not for this long was cancelled and must not block the ones behind it
    private static readonly TimeSpan Forgotten = TimeSpan.FromMinutes(3);

    private readonly Lock _gate = new();
    private readonly List<(LaunchId Launch, DateTimeOffset Asked)> _waiting = [];
    private DateTimeOffset _released = DateTimeOffset.MinValue;

    /// <summary>Whether <paramref name="launch"/> may start now.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>Null to start; else SND-LAUNCH-020 with the sentence that says what it waits for.</returns>
    public async ValueTask<Error?> Ask(LaunchId launch, CancellationToken cancellationToken)
    {
        var least = await needed(cancellationToken).ConfigureAwait(false);
        var free = least > 0 ? await available(cancellationToken).ConfigureAwait(false) : null;
        lock (_gate)
        {
            var now = time.GetUtcNow();
            _ = _waiting.RemoveAll(w => now - w.Asked > Forgotten);
            var place = _waiting.FindIndex(w => w.Launch == launch);
            var enough = free is null || free >= least;
            if (enough && (_waiting.Count == 0 || free is null || (place == 0 && now - _released >= Growth)))
            {
                if (place >= 0)
                {
                    _waiting.RemoveAt(place);
                    _released = now;
                }

                return null;
            }

            if (place < 0)
            {
                _waiting.Add((launch, now));
            }
            else
            {
                _waiting[place] = (launch, now);
            }

            return SindriErrors.LaunchSessionWait.With($"{MemoryWaits.Sentence}{Gigabytes(free ?? 0)} available, {Gigabytes(least)} needed. It starts by itself.");
        }
    }

    private static string Gigabytes(long bytes) => (bytes / (1024d * 1024 * 1024)).ToString("0.#", CultureInfo.InvariantCulture) + " GB";
}
