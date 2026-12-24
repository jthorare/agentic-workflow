using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Resume;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Features.WorkflowResume;

/// <summary>
/// Singleton incremental cursor over resume ledger events (issue 5252): avoids re-scanning the entire ledger from seq=0 on every 15s recovery tick.
/// Only events strictly after <see cref="Snapshot.ScannedTo"/> are read; when the store resets (head &lt; ScannedTo), the cursor resets automatically.
/// </summary>
internal sealed class WorkflowResumeLedgerCursor
{
    private readonly Lock _sync = new();
    private readonly List<TrackedIntent> _pending = [];
    private readonly HashSet<string> _answeredKeys = new(StringComparer.Ordinal);
    private readonly HashSet<string> _stoppedKeys = new(StringComparer.Ordinal);
    private long _scannedTo;
    private bool _initialized;

    internal sealed record Snapshot(bool Initialized, long ScannedTo, IReadOnlyList<WorkflowResumeIntentPayload> Pending);

    public Snapshot Read()
    {
        lock (_sync)
        {
            return new Snapshot(_initialized, _scannedTo, [.. _pending.Select(static i => i.Payload)]);
        }
    }

    public void MarkEmptyAt(long head)
    {
        lock (_sync)
        {
            _pending.Clear();
            _answeredKeys.Clear();
            _stoppedKeys.Clear();
            _scannedTo = head;
            _initialized = true;
        }
    }

    public void Reset()
    {
        lock (_sync)
        {
            _pending.Clear();
            _answeredKeys.Clear();
            _stoppedKeys.Clear();
            _scannedTo = 0;
            _initialized = false;
        }
    }

    public IReadOnlyList<WorkflowResumeIntentPayload> ApplyDelta(long scannedTo, IReadOnlyList<LedgerEvent> events, EventFactory factory)
    {
        lock (_sync)
        {
            foreach (var recorded in events)
            {
                if (recorded.Sequence <= _scannedTo && _initialized)
                {
                    continue;
                }

                FoldLocked(recorded, factory);
            }

            if (scannedTo > _scannedTo)
            {
                _scannedTo = scannedTo;
            }

            _initialized = true;
            _ = _pending.RemoveAll(i => _answeredKeys.Contains(i.AnsweredKey) || _stoppedKeys.Contains(i.StoppedKey));
            return [.. _pending.Select(static i => i.Payload)];
        }
    }

    private void FoldLocked(LedgerEvent recorded, EventFactory factory)
    {
        if (string.Equals(recorded.Envelope.Type, EventTypes.WorkflowResumeRequested, StringComparison.Ordinal))
        {
            var parsed = factory.Payload<WorkflowResumeIntentPayload>(recorded);
            if (parsed.IsSuccess)
            {
                var p = parsed.Value;
                var attempt = p.ClaimAttempt ?? 1;
                var answeredKey = WorkflowResumeKeys.Answered(p.Run, p.Node, p.Item);
                var stoppedKey = WorkflowResumeKeys.Stopped(p.Run, p.Node, p.Item, p.QuestionSequence, attempt);
                if (!_answeredKeys.Contains(answeredKey) && !_stoppedKeys.Contains(stoppedKey))
                {
                    _pending.Add(new TrackedIntent(answeredKey, stoppedKey, p));
                }
            }

            return;
        }

        if (string.Equals(recorded.Envelope.Type, EventTypes.WorkflowAnswered, StringComparison.Ordinal))
        {
            _ = _answeredKeys.Add(recorded.IdempotencyKey);
        }
        else if (string.Equals(recorded.Envelope.Type, EventTypes.WorkflowResumeStopped, StringComparison.Ordinal))
        {
            _ = _stoppedKeys.Add(recorded.IdempotencyKey);
        }
    }

    private sealed record TrackedIntent(string AnsweredKey, string StoppedKey, WorkflowResumeIntentPayload Payload);
}
