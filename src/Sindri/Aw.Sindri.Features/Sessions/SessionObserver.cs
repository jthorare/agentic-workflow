using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Features.Sessions;

/// <summary>Turns a discovered process into the session a client sees: merged state, scrubbed title, repo, launch and lane (collector spec §4.2, §4.3, §12).</summary>
internal sealed class SessionObserver(ITranscripts transcripts, ITextScrubber scrubber, SessionRepos repos)
{
    private const int TitleLimit = 80;

    internal ObservedSession Observe(Candidate candidate, DateTimeOffset now, ObservedSession? previous)
    {
        var transcript = transcripts.LastWrite(candidate.Agent, candidate.IdKnown ? candidate.Session : null, candidate.TranscriptHint);
        var merged = SessionStateRules.Merge(new StateInputs(candidate.Record, candidate.Hook, transcript, now));
        var env = candidate.Environment;
        return new ObservedSession(candidate.Ref, candidate.Process.Pid, candidate.Process.StartTicks, merged.State, merged.Source, Since(candidate.Process, merged, previous))
        {
            IdKnown = candidate.IdKnown,
            Reason = merged.Reason,
            Tool = merged.Tool,
            Estimated = merged.Estimated,
            Cwd = candidate.Cwd,
            Repo = repos.Lookup(candidate.Cwd),
            Host = candidate.Host,
            Title = Title(candidate.Record?.Name),
            LaunchId = env.TryGetValue("AW_SINDRI_LAUNCH", out var launch) && LaunchId.TryFrom(launch, out var id) ? id : null,
            Team = env.GetValueOrDefault("AW_META_TEAM"),
            Lane = env.GetValueOrDefault("AW_META_LANE"),
            StartedAt = candidate.Record?.StartedAt,
        };
    }

    // An estimate has no time of its own, so an unchanged one keeps its first. A read idle or asking state takes the time of its last event. A running one keeps
    // the time it began: the hook writes a new time at every tool call (issue 6840). Another process of the same session begins anew.
    private static DateTimeOffset Since(ProcessEntry process, MergedState merged, ObservedSession? previous)
    {
        if (previous is null || previous.State != merged.State || previous.Reason != merged.Reason)
        {
            return merged.Since;
        }

        var estimated = merged.Source is StateSource.Transcript or StateSource.None;
        var stillRunning = merged.State == SessionState.Running && previous.Since != default && (previous.Pid, previous.StartTicks) == (process.Pid, process.StartTicks);
        return estimated || stillRunning ? previous.Since : merged.Since;
    }

    private string? Title(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var scrubbed = scrubber.Scrub(name).Trim();
        return scrubbed.Length == 0 ? null : scrubbed.Length > TitleLimit ? scrubbed[..TitleLimit] : scrubbed;
    }
}
