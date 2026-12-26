using System.Globalization;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Sessions;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>Whether a session is known to have no transcript, which is what says that its conversation can't be resumed.</summary>
[Trait("Lane", "integration")]
public sealed class TranscriptFilesMissingTests : IDisposable
{
    private readonly TempHome _owner = new();
    private readonly TempHome _other = new();

    public void Dispose()
    {
        _owner.Dispose();
        _other.Dispose();
    }

    [Fact]
    public void A_session_no_project_folder_holds_is_missing()
    {
        Write(_owner.Path, ".claude/projects/-repo/another.jsonl");

        Assert.True(Missing(Files()));
    }

    [Fact]
    public void A_transcript_is_found_past_any_number_of_project_folders()
    {
        for (var i = 0; i < 100; i++)
        {
            Write(_owner.Path, Folder(i, "another"));
        }

        for (var i = 0; i < 100; i++)
        {
            Write(_owner.Path, Folder(i, Session(i)));
        }

        Assert.All(Enumerable.Range(0, 100), i => Assert.False(Missing(Files(), Session(i))));
    }

    [Fact]
    public void A_transcript_under_an_agent_home_is_not_missing()
    {
        Write(_owner.Path, ".claude/projects/-repo/another.jsonl");
        Write(_other.Path, "projects/-repo/sess-1.jsonl");

        Assert.False(Missing(Files(("~/.claude", "/nonexistent-fixture-root"), ("~/.claude", _other.Path))));
    }

    [Fact]
    public void With_no_projects_folder_it_cant_be_told() => Assert.False(Missing(Files()));

    [Fact]
    public void With_no_transcripts_glob_it_cant_be_told()
    {
        Write(_owner.Path, ".claude/projects/-repo/another.jsonl");

        Assert.False(Files().Missing(Agent(glob: null), SessionId.From("sess-1")));
    }

    private static string Session(int number) => string.Create(CultureInfo.InvariantCulture, $"sess-{number}");

    private static string Folder(int number, string session) => string.Create(CultureInfo.InvariantCulture, $".claude/projects/-repo-{number:000}/{session}.jsonl");

    private TranscriptFiles Files(params (string Prefix, string Home)[] homes) =>
        new(_owner.Path, [.. homes.Select(static h => KeyValuePair.Create(h.Prefix, h.Home))]);

    private static bool Missing(TranscriptFiles files, string session = "sess-1") => files.Missing(Agent("~/.claude/projects/*/{sessionId}.jsonl"), SessionId.From(session));

    private static AgentEntry Agent(string? glob) => new(AgentId.From("claude-code"), "Claude Code", "claude", ProcessName: null, Transcripts: glob, Resume: null);

    private static void Write(string root, string relative)
    {
        var path = Path.Combine(root, relative);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "{}");
    }
}
