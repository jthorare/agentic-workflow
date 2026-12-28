using Aw.Redaction;
using Aw.Transcripts.Core;
using Aw.Transcripts.Infrastructure;
using Aw.Transcripts.Infrastructure.Reading;

namespace Aw.Transcripts.Tests.Fixtures;

/// <summary>A throwaway directory holding a Claude, a Codex, a Cursor and an Antigravity root, and the file corpus over them.</summary>
internal sealed class TempRoots : IDisposable
{
    public TempRoots()
    {
        Root = Directory.CreateTempSubdirectory("aw-transcripts-").FullName;
        Claude = Path.Combine(Root, "claude", "projects");
        Codex = Path.Combine(Root, "codex", "sessions");
        Cursor = Path.Combine(Root, "cursor", "projects");
        Antigravity = Path.Combine(Root, "antigravity", "conversations");
    }

    public string Root { get; }

    public string Claude { get; }

    public string Codex { get; }

    public string Cursor { get; }

    public string Antigravity { get; }

    public IReadOnlyList<TranscriptRoot> Roots =>
    [
        new(TranscriptProvider.ClaudeCode, Claude),
        new(TranscriptProvider.Codex, Codex),
        new(TranscriptProvider.Cursor, Cursor),
        new(TranscriptProvider.Antigravity, Antigravity),
    ];

    public FileTranscriptCorpus Corpus(IReadOnlyList<WorktreeRoot>? worktreeRoots = null) =>
        new(new TranscriptsSettings(Roots) { WorktreeRoots = worktreeRoots ?? [] }, new TranscriptFileReader(Redactor.Default));

    /// <summary>The reader that follows one session's messages.</summary>
    public FileSessionMessages Messages(TimeProvider? clock = null) =>
        new(new TranscriptsSettings(Roots), new TranscriptFileReader(Redactor.Default), clock ?? TimeProvider.System);

    /// <summary>Adds text to the end of a file under the root, as the agent does.</summary>
    public void Append(string relative, string text) => File.AppendAllText(Path.Combine(Root, relative), text);

    /// <summary>Writes a file under the root (directories made) and sets its write time.</summary>
    public string Write(string relative, DateTimeOffset writtenAt, params string[] lines)
    {
        var path = Path.Combine(Root, relative);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!); // why: a path under Root always has a parent
        File.WriteAllText(path, string.Join('\n', lines) + "\n");
        File.SetLastWriteTimeUtc(path, writtenAt.UtcDateTime);
        return path;
    }

    public void Dispose() => Directory.Delete(Root, recursive: true);
}
