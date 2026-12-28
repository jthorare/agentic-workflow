using Aw.Kernel;
using Aw.Transcripts.Core;
using Aw.Transcripts.Core.Ports;
using Aw.Transcripts.Core.Refs;
using Aw.Transcripts.Core.Sessions;
using Aw.Transcripts.Infrastructure.Files;
using Aw.Transcripts.Infrastructure.Reading;
using Aw.Transcripts.Infrastructure.Repos;

namespace Aw.Transcripts.Infrastructure;

/// <summary>
/// <see cref="ITranscriptCorpus"/> over the transcript files under the roots. A list stats every file and reads only
/// the ones written since the time asked (plus, for dedupe, the files beside them that were still being written when
/// they started: see <see cref="SessionDedupe"/>). A ref resolves by hashing every file's path, without opening one.
/// </summary>
/// <param name="settings">The roots.</param>
/// <param name="reader">Reads one file.</param>
internal sealed class FileTranscriptCorpus(TranscriptsSettings settings, TranscriptFileReader reader) : ITranscriptCorpus, ILastAgentReply
{
    private const int TailBytes = 4 * 1024 * 1024;

    private readonly RepoResolver _repos = new(settings.WorktreeRoots);

    public async ValueTask<Result<IReadOnlyList<TranscriptSession>>> ListSessions(SessionQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var all = TranscriptFileFinder.Find(settings.Roots).Where(f => query.Provider is not { } p || f.Provider == p).ToList();
        var dedupe = new SessionDedupe(reader, all);
        List<TranscriptSession> sessions = [];
        foreach (var file in all.Where(f => f.ModifiedAt >= query.Since && (query.IncludeSubagents || !f.IsSubagentByPlace)))
        {
            // An unreadable file (deleted or locked mid-scan) is left out of the list, not an error for the rest.
            if (await dedupe.Turns(file, withTurns: false, cancellationToken).ConfigureAwait(false) is { IsSuccess: true } read)
            {
                sessions.Add(Session(file, read.Value.Parsed, read.Value.HumanTurns, all));
            }
        }

        return sessions
            .Where(s => (query.IncludeSubagents || !s.IsSubagent) && (query.Repo is null || string.Equals(s.Repo, query.Repo, StringComparison.Ordinal)))
            .OrderByDescending(s => s.LastWrittenAt)
            .ThenBy(s => s.Ref.Value, StringComparer.Ordinal)
            .ToList();
    }

    public async ValueTask<Result<SessionTranscript>> ReadSession(SessionRef session, CancellationToken cancellationToken)
    {
        var all = TranscriptFileFinder.Find(settings.Roots);
        var matches = all.Where(f => f.SessionOf() == session).Take(2).ToList();
        if (matches.Count == 0)
        {
            return TranscriptsErrors.SessionNotFound.With($"no transcript under the roots has the ref {session.Value}");
        }

        if (matches.Count > 1)
        {
            return TranscriptsErrors.AmbiguousRef.With($"two transcript files share the ref {session.Value}");
        }

        var file = matches[0];
        var read = await new SessionDedupe(reader, all).Turns(file, withTurns: true, cancellationToken).ConfigureAwait(false);
        return read.Map(r => new SessionTranscript(Session(file, r.Parsed, r.HumanTurns, all), r.Turns, r.Parsed.SkippedLines));
    }

    public async ValueTask<AgentReply?> Of(string agentSession, TranscriptProvider? provider, CancellationToken cancellationToken)
    {
        _ = provider;
        var file = TranscriptFileFinder.Find(settings.Roots)
            .Where(f => !f.IsSubagentByPlace && Path.GetFileNameWithoutExtension(f.Path).EndsWith(agentSession, StringComparison.OrdinalIgnoreCase))
            .MaxBy(static f => f.ModifiedAt);
        if (file is null)
        {
            return null;
        }

        var read = await reader.Read(file, cancellationToken, tailBytes: TailBytes).ConfigureAwait(false);
        if (read is { IsSuccess: true, Value.IsTail: true } && LastMessage.Of(read.Value.Entries) is null)
        {
            read = await reader.Read(file, cancellationToken).ConfigureAwait(false);   // why: one tool result can be longer than the tail, and the message stands before it
        }

        if (read.IsError)
        {
            return null;
        }

        var start = read.Value.IsTail ? await reader.ReadStart(file, TailBytes, cancellationToken).ConfigureAwait(false) : read;
        return start.IsError ? null : new AgentReply(LastMessage.Of(read.Value.Entries), start.Value.Cwd, start.Value.First);
    }

    private TranscriptSession Session(TranscriptFile file, ParsedFile parsed, int humanTurns, IReadOnlyList<TranscriptFile> all)
    {
        var parent = ParentOf(file, parsed, all);
        return new TranscriptSession(
            file.SessionOf(),
            file.Provider,
            parsed.First ?? file.ModifiedAt,
            file.ModifiedAt,
            parsed.Cwd is { } cwd ? _repos.Resolve(cwd) : null,
            file.IsSubagentByPlace || parsed.IsSubagent,
            parent?.SessionOf(),
            humanTurns);
    }

    // The parent's file: by place for Claude Code and Cursor, by the parent thread id in a Codex rollout's name.
    private static TranscriptFile? ParentOf(TranscriptFile file, ParsedFile parsed, IReadOnlyList<TranscriptFile> all)
    {
        if (file.ParentPath is { } path)
        {
            return all.FirstOrDefault(f => string.Equals(f.Path, path, StringComparison.Ordinal));
        }

        if (file.Provider == TranscriptProvider.Antigravity && parsed.ParentThread is { Length: > 0 } parent)
        {
            return all.FirstOrDefault(f => f.Provider == file.Provider && string.Equals(f.Directory, file.Directory, StringComparison.Ordinal)
                && string.Equals(Path.GetFileNameWithoutExtension(f.Path), parent, StringComparison.Ordinal));
        }

        return parsed.ParentThread is { Length: > 0 } thread
            ? all.FirstOrDefault(f => f.Provider == TranscriptProvider.Codex && f.Path.EndsWith($"-{thread}.jsonl", StringComparison.Ordinal))
            : null;
    }
}
