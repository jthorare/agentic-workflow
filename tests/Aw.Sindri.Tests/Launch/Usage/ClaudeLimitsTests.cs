using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Infrastructure.Launch.Usage;

#pragma warning disable MA0136 // why: the raw strings are JSON, where a line end changes nothing

namespace Aw.Sindri.Tests.Launch.Usage;

/// <summary>A Claude Code transcript says that its session stopped on a usage limit (issue 5953), over fixture files (never the real ~/.claude).</summary>
[Lane(TestLane.Unit)]
public sealed class ClaudeLimitsTests : IDisposable
{
    private const string Session = "aaaaaaaa-0000-4000-8000-000000000001";
    private const string Transcript = "-work-tree/" + Session + ".jsonl";
    private const string Prompt = """{"type":"user","message":{"role":"user","content":"go on"},"timestamp":"2026-10-18T20:00:00.000Z"}""";
    private const string Answer = """{"type":"assistant","message":{"role":"assistant","content":[{"type":"text","text":"done"}]},"timestamp":"2026-10-18T19:00:00.000Z"}""";
    private const string Aside = """{"type":"assistant","isSidechain":true,"message":{"role":"assistant","content":[]},"timestamp":"2026-10-18T20:00:00.000Z"}""";
    private const string Note = """{"type":"system","subtype":"turn_duration","timestamp":"2026-10-18T20:00:00.000Z"}""";
    private const string Output = """{"type":"user","message":{"role":"user","content":"<local-command-stdout>made up output</local-command-stdout>"},"timestamp":"2026-10-18T20:00:01.000Z"}""";
    private static readonly DateTimeOffset _at = new(2026, 10, 18, 19, 58, 0, TimeSpan.Zero);
    private readonly UsageFixture _files = new();

    public void Dispose() => _files.Dispose();

    private static string Error(string error) =>
        $$"""{"type":"assistant","message":{"role":"assistant","content":[{"type":"text","text":"stopped"}]},"error":"{{error}}","isApiErrorMessage":true,"timestamp":"2026-10-18T19:58:00.000Z"}""";

    private static string Command(string tag) =>
        $$"""{"type":"user","message":{"role":"user","content":"<{{tag}}>made-up</{{tag}}>"},"timestamp":"2026-10-18T20:00:00.000Z"}""";

    private DateTimeOffset? Read() => new ClaudeLimits([_files.Root]).LimitedAt(SessionId.From(Session));

    [Theory]
    [InlineData("rate_limit")]
    [InlineData("billing_error")]
    public void A_transcript_that_ends_on_a_limit_says_when(string error)
    {
        _files.Write(Transcript, Answer, Error(error), Aside, Note);

        Assert.Equal(_at, Read());
    }

    [Fact]
    public void Another_API_error_is_no_limit()
    {
        _files.Write(Transcript, Error("server_error"));

        Assert.Null(Read());
    }

    [Theory]
    [InlineData(Prompt)]
    [InlineData(Answer)]
    public void A_turn_after_the_limit_ends_it(string later)
    {
        _files.Write(Transcript, Error("rate_limit"), later);

        Assert.Null(Read());
    }

    [Theory]
    [InlineData("command-name")]
    [InlineData("command-message")]
    public void A_local_command_after_the_limit_leaves_it(string tag)
    {
        _files.Write(Transcript, Error("rate_limit"), Command(tag), Output);

        Assert.Equal(_at, Read());
    }

    [Fact]
    public void The_answer_to_a_custom_command_ends_the_limit()
    {
        _files.Write(Transcript, Error("rate_limit"), Command("command-message"), Answer);

        Assert.Null(Read());
    }

    [Fact]
    public void Another_sessions_transcript_is_not_read()
    {
        _files.Write("-work-tree/another.jsonl", Error("rate_limit"));

        Assert.Null(Read());
    }
}
