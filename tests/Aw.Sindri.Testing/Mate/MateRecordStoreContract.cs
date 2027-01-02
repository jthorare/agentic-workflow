using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;
using Xunit;

namespace Aw.Sindri.Testing.Mate;

/// <summary>Each Mate home starts empty and keeps only its last saved record.</summary>
public abstract class MateRecordStoreContract
{
    private static readonly MateRecord _running = new(
        Wanted: true, AgentId.From("codex"), SessionId.From("0a1b2c3d-0000-4000-8000-00000000000a"), "This is a new conversation: a reason.")
    {
        ForwarderPort = 4242,
        Launch = A.FirstLaunchId,
        RexBlock = "block:01a2951f-49fe-79e7-84b0-b9300f3a87e0",
    };

    /// <summary>Opens the same home on every call within a test.</summary>
    /// <returns>The store for that home.</returns>
    protected abstract IMateRecordStore Create();

    [Fact]
    public void A_home_that_never_ran_a_mate_has_no_record()
    {
        var loaded = Create().Load();

        Expect.True(!loaded.IsError);
        Expect.True(loaded.Value is null);
    }

    [Fact]
    public void A_saved_record_reads_back_with_every_field()
    {
        Expect.True(!Create().Save(_running).IsError);

        Expect.Equal(_running, Create().Load().Value);
    }

    [Fact]
    public void A_replacement_clears_the_previous_agent_conversation_and_note()
    {
        var stopped = new MateRecord(Wanted: false);
        Expect.True(!Create().Save(_running).IsError);

        Expect.True(!Create().Save(stopped).IsError);
        Expect.Equal(stopped, Create().Load().Value);
    }

    [Fact]
    public void What_a_switch_needs_reads_back()
    {
        var switched = _running with
        {
            Model = "gpt-5-astra",
            Effort = "high",
            Picked = true,
            Resent = "01a2951f-49fe-7887-b000-c1ea7b801a23",
            Others = new Dictionary<string, SessionId>(StringComparer.Ordinal) { ["claude-code"] = SessionId.From("0a1b2c3d-0000-4000-8000-00000000000b") },
            Out = new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal) { ["claude-code"] = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero) },
            Next = new MateChoice(AgentId.From("antigravity"), "gemini-4-neon-high", Picked: true),
        };
        Expect.True(!Create().Save(switched).IsError);

        var read = Create().Load().Value;

        Expect.True(read?.Others?["claude-code"] == switched.Others["claude-code"]);
        Expect.True(read?.Out?["claude-code"] == switched.Out["claude-code"]);
        Expect.Equal(switched, read! with { Others = switched.Others, Out = switched.Out });
    }
}
