using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Meta.Core;
using Aw.Meta.Core.Coordination;
using Aw.Meta.Core.Events;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Features.ProblemSync;

/// <summary>
/// Turns one session's problem files (the retry guard's state file and every producer's problem feed file, docs/hooks/problem-feed.md) into problem events, on edges only: it compares the open problem keys of the file
/// with the set kept in the key-value store for that session and appends problem.opened, problem.changed, problem.escalated,
/// problem.resolved and problem.overridden for the differences. A second run on the same file appends nothing. Two runs at once
/// claim the edge by compare-and-set on the stored row, and only the one that wins appends. The row is written before the events and
/// holds them in its pending list, so delivery is at least once: a process killed between the two, or an append that fails, leaves
/// the events pending and the next run appends them first, then its own. A winner clears the list after the last append. A run
/// that loses the claim leaves pending events that appeared after its first read to the winner that is flushing them. An event
/// can still appear twice, when two runs both start on the same leftover pending events or a run dies after an append but before the clear. No file means
/// no open problems. A file that cannot be read, has another version or has no problems object never resolves anything: its producer's
/// remembered problems stay open while the other files sync, and the response carries a warning; when every file there is unusable,
/// nothing is written, so the retry guard's own fail-open still works. The events carry the key, kind, resource, tool and counts, never error text.
/// </summary>
/// <param name="files">The retry guard's state files and the problem feed files.</param>
/// <param name="values">Holds each session's last open set.</param>
/// <param name="events">Appends the events.</param>
/// <param name="clock">Dates the events.</param>
internal sealed class SyncProblemsService(IRetryGuardFiles files, IKeyValueStore values, MetaEventSink events, TimeProvider clock) : IService<SyncProblemsRequest, SyncProblemsResponse>
{
    private const int Attempts = 5;

    private const string GuardProducer = "retry-guard";

    public async ValueTask<Result<SyncProblemsResponse>> Handle(SyncProblemsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var sources = await ReadSources(request.Session, cancellationToken).ConfigureAwait(false);
        if (sources.IsError)
        {
            return Skipped(sources.Error.Message);
        }

        var (snapshot, keep, warning) = Merge(sources.Value);
        if (snapshot is null && keep.Count > 0)
        {
            return Skipped(warning ?? "no problem file can be used");   // every file there is unusable: nothing is resolved, nothing is written
        }

        var claimed = await Claim(request.Session, snapshot, keep, cancellationToken).ConfigureAwait(false);
        return claimed.IsSuccess && warning is not null ? claimed.Value with { Warning = warning } : claimed;
    }

    // The retry guard's file and every feed file of the session, each as (producer, text); a null text is a file that is there and cannot be read.
    private async ValueTask<Result<List<ProblemFeedFile>>> ReadSources(string session, CancellationToken cancellationToken)
    {
        var guard = await files.Read(session, cancellationToken).ConfigureAwait(false);
        if (guard.IsError)
        {
            return guard.Error;
        }

        var feeds = await files.ReadFeeds(session, cancellationToken).ConfigureAwait(false);
        if (feeds.IsError)
        {
            return feeds.Error;
        }

        List<ProblemFeedFile> all = [];
        if (guard.Value is { } body)
        {
            all.Add(new ProblemFeedFile(GuardProducer, body));
        }

        all.AddRange(feeds.Value);
        return all;
    }

    // The union of the files that parse. A file that does not parse (or cannot be read) keeps its producer's remembered keys open
    // ("Keep"); the others sync. No file at all is a null snapshot with nothing kept: no problem is open.
    private static (GuardSnapshot? Snapshot, IReadOnlyList<string> Keep, string? Warning) Merge(List<ProblemFeedFile> sources)
    {
        if (sources.Count == 0)
        {
            return (null, [], null);
        }

        var problems = new SortedDictionary<string, ProblemFacts>(StringComparer.Ordinal);
        List<OverrideFacts> overrides = [];
        List<string> keep = [];
        string? warning = null;
        var parsedAny = false;
        foreach (var source in sources)
        {
            var label = string.Equals(source.Producer, GuardProducer, StringComparison.Ordinal) ? "retry guard state file" : source.Producer + " problem feed file";
            var parsed = source.Text is null ? new GuardParse(Snapshot: null, "the " + label + " cannot be read") : GuardFile.Parse(source.Text, label);
            if (parsed.Snapshot is null)
            {
                keep.Add(source.Producer);
                warning ??= parsed.Problem ?? ("the " + label + " cannot be used");
                continue;
            }

            parsedAny = true;
            foreach (var problem in parsed.Snapshot.Problems)
            {
                problems[problem.Key] = problems.TryGetValue(problem.Key, out var first) ? first with { Failures = first.Failures + problem.Failures, Denies = first.Denies + problem.Denies, Advisories = first.Advisories + problem.Advisories } : problem;
            }

            overrides.AddRange(parsed.Snapshot.Overrides);
        }

        return (parsedAny ? new GuardSnapshot([.. problems.Values], overrides) : null, keep, warning);
    }

    // The memory to write: the stored pending events first, then the new ones. The remembered problems of a producer whose file is
    // unusable ("keep") count as still open, so the diff neither resolves nor changes them; the overrides seen stay as they were when the
    // retry guard's file is the unusable one.
    private ProblemMemory Plan(string session, GuardSnapshot? current, IReadOnlyList<string> keep, string? stored)
    {
        var memory = ProblemMemory.Parse(stored);
        if (keep.Count > 0)
        {
            var carried = memory.Open.Where(e => keep.Contains(ProducerOf(e.Key), StringComparer.Ordinal)).Select(e => e.Value.Facts(e.Key));
            current = new GuardSnapshot([.. current?.Problems ?? [], .. carried], current?.Overrides ?? []);
        }

        var diff = ProblemDiff.Compute(session, memory, current, clock.GetUtcNow());
        var next = keep.Contains(GuardProducer, StringComparer.Ordinal) ? diff.Next with { SeenOverrides = memory.SeenOverrides } : diff.Next;
        return next with { Pending = [.. memory.Pending, .. diff.Events.Select(PendingEvent.Of)] };
    }

    // A key is <session>|<kind>|<resource>|<policy>, the policy <producer>/<number>: the producer is what follows the last bar, up to the slash.
    private static string ProducerOf(string key)
    {
        var policy = key[(key.LastIndexOf('|') + 1)..];
        var slash = policy.IndexOf('/', StringComparison.Ordinal);
        return slash < 0 ? policy : policy[..slash];
    }

    private static SyncProblemsResponse Skipped(string warning) => new(0, 0, 0, 0, 0, warning);

    // The response counts what the run appended: the pending events it flushed (retried ones and its own new ones), by kind.
    private static SyncProblemsResponse Counts(IReadOnlyList<PendingEvent> written) => new(
        written.Count(static e => e.Kind == "problem.opened"),
        written.Count(static e => e.Kind == "problem.changed"),
        written.Count(static e => e.Kind == "problem.escalated"),
        written.Count(static e => e.Kind == "problem.resolved"),
        written.Count(static e => e.Kind == "problem.overridden"));

    // Writes the new memory only if the row is still what this run read; the run that wins appends the events, a loser reads again and
    // finds the edges already claimed.
    private async ValueTask<Result<SyncProblemsResponse>> Claim(string session, GuardSnapshot? current, IReadOnlyList<string> keep, CancellationToken cancellationToken)
    {
        var key = KvKeys.ProblemSync(session);
        IReadOnlyList<PendingEvent>? leftovers = null;
        for (var attempt = 0; attempt < Attempts; attempt++)
        {
            var stored = await values.Get(key, cancellationToken).ConfigureAwait(false);
            if (stored.IsError)
            {
                return stored.Error;
            }

            var pending = ProblemMemory.Parse(stored.Value).Pending;
            if (HasNewPending(pending, leftovers ??= pending))
            {
                return Counts([]);
            }

            var next = Plan(session, current, keep, stored.Value);
            var json = next.ToJson();
            if (next.Pending.Count == 0 && (string.Equals(json, stored.Value, StringComparison.Ordinal) || (stored.Value is null && next.IsEmpty)))
            {
                return Counts(next.Pending);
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

            return await FlushCounted(key, next, json, cancellationToken).ConfigureAwait(false);
        }

        return Skipped("another problem-sync kept changing the stored set; nothing was written");
    }

    // Pending events in the row at this run's first read are leftovers of a dead or failed run: this run flushes them. Pending events
    // that show up later belong to a live winner that is flushing them: leave them to it (the next sync diffs the files again).
    private static bool HasNewPending(IReadOnlyList<PendingEvent> pending, IReadOnlyList<PendingEvent> leftovers) => pending.Any(e => !leftovers.Contains(e));

    private async ValueTask<Result<SyncProblemsResponse>> FlushCounted(string key, ProblemMemory written, string writtenJson, CancellationToken cancellationToken)
    {
        var failure = await Flush(key, written, writtenJson, cancellationToken).ConfigureAwait(false);
        return failure is { } error ? error : Counts(written.Pending);
    }

    // Appends the pending events in order. On a failure it keeps the ones not yet appended in the row (best effort) and returns the
    // error; after the last append it clears the list (a lost clear only means a later duplicate).
    private async ValueTask<Error?> Flush(string key, ProblemMemory written, string writtenJson, CancellationToken cancellationToken)
    {
        for (var i = 0; i < written.Pending.Count; i++)
        {
            var appended = await events.Append(written.Pending[i].ToEvent(), cancellationToken).ConfigureAwait(false);
            if (appended.IsError)
            {
                if (i > 0)
                {
                    var rest = written with { Pending = [.. written.Pending.Skip(i)] };
                    _ = await values.SetIf(key, writtenJson, rest.ToJson(), cancellationToken).ConfigureAwait(false);
                }

                return appended.Error;
            }
        }

        _ = await values.SetIf(key, writtenJson, (written with { Pending = [] }).ToJson(), cancellationToken).ConfigureAwait(false);
        return null;
    }
}
