using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;
using Xunit;

namespace Aw.Sindri.Testing.Mate;

/// <summary>Each Mate home starts empty and keeps only its last saved record.</summary>
public abstract class MateRecordStoreContract
{
    private static readonly MateRecord _running = new(Wanted: true, AgentId.From("codex"), SessionId.From("0a1b2c3d-0000-4000-8000-00000000000a"), "This is a new conversation: a reason.");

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
}
