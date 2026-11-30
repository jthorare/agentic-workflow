using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Meta.Core;
using Aw.Meta.Core.Coordination;
using Aw.Meta.Core.Events;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Features.ProblemSync;

/// <summary>
/// Turns one session's retry guard state file into problem events, on edges only: it compares the open problem keys of the file
/// with the set kept in the key-value store for that session and appends problem.opened, problem.changed, problem.escalated,
/// problem.resolved and problem.overridden for the differences. A second run on the same file appends nothing. Two runs at once
/// claim the edge by compare-and-set on the stored row, and only the one that wins appends. The row is written before the events,
/// so an event is written at most once: a process killed between the two, or an append that fails, loses those events (appending
/// first would let two runs at once append the same edge). A file that is missing means no open problems; a file that cannot be
/// read, has another version or has no problems object writes nothing and returns a warning, so the retry guard's own fail-open
/// still works. The events carry the key, kind, resource, tool and counts, never error text.
/// </summary>
/// <param name="files">The retry guard's state files.</param>
/// <param name="values">Holds each session's last open set.</param>
/// <param name="events">Appends the events.</param>
/// <param name="clock">Dates the events.</param>
internal sealed class SyncProblemsService(IRetryGuardFiles files, IKeyValueStore values, MetaEventSink events, TimeProvider clock) : IService<SyncProblemsRequest, SyncProblemsResponse>
{
    private const int Attempts = 5;

    public async ValueTask<Result<SyncProblemsResponse>> Handle(SyncProblemsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var text = await files.Read(request.Session, cancellationToken).ConfigureAwait(false);
        if (text.IsError)
        {
            return Skipped(text.Error.Message);
        }

        GuardSnapshot? current = null;
        if (text.Value is { } body)
        {
            var parsed = GuardFile.Parse(body);
            if (parsed.Snapshot is null)
            {
                return Skipped(parsed.Problem ?? "the retry guard state file cannot be used");
            }

            current = parsed.Snapshot;
        }

        return await Claim(request.Session, current, cancellationToken).ConfigureAwait(false);
    }

    private static SyncProblemsResponse Skipped(string warning) => new(0, 0, 0, 0, 0, warning);

    private static SyncProblemsResponse Counts(IReadOnlyList<MetaEvent> written) => new(
        written.Count(static e => e.Kind == "problem.opened"),
        written.Count(static e => e.Kind == "problem.changed"),
        written.Count(static e => e.Kind == "problem.escalated"),
        written.Count(static e => e.Kind == "problem.resolved"),
        written.Count(static e => e.Kind == "problem.overridden"));

    // Writes the new memory only if the row is still what this run read; the run that wins appends the events, a loser reads again and
    // finds the edges already claimed.
    private async ValueTask<Result<SyncProblemsResponse>> Claim(string session, GuardSnapshot? current, CancellationToken cancellationToken)
    {
        var key = KvKeys.ProblemSync(session);
        for (var attempt = 0; attempt < Attempts; attempt++)
        {
            var stored = await values.Get(key, cancellationToken).ConfigureAwait(false);
            if (stored.IsError)
            {
                return stored.Error;
            }

            var diff = ProblemDiff.Compute(session, ProblemMemory.Parse(stored.Value), current, clock.GetUtcNow());
            var json = diff.Next.ToJson();
            if (diff.Events.Count == 0 && (string.Equals(json, stored.Value, StringComparison.Ordinal) || (stored.Value is null && diff.Next.IsEmpty)))
            {
                return Counts(diff.Events);
            }

            var claimed = await values.SetIf(key, stored.Value, json, cancellationToken).ConfigureAwait(false);
            if (claimed.IsError)
            {
                return claimed.Error;
            }

            if (!claimed.Value)
            {
                continue;
            }

            foreach (var metaEvent in diff.Events)
            {
                await events.Emit(metaEvent, cancellationToken).ConfigureAwait(false);
            }

            return Counts(diff.Events);
        }

        return Skipped("another problem-sync kept changing the stored set; nothing was written");
    }
}
