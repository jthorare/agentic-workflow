using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Infrastructure.Mate;

namespace Aw.Sindri.Tests.Mate;

/// <summary>The Mate's record file (issue 5966): what a start saved is what the next control plane reads, and a home from before the file starts nothing by itself.</summary>
public sealed class FileMateRecordStoreTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("aw-mate-record-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact, Trait("Lane", "unit")]
    public void A_saved_record_is_read_back_by_a_new_store()
    {
        var record = new MateRecord(Wanted: true, AgentId.From("codex"), SessionId.From("0a1b2c3d-0000-4000-8000-00000000000a"), "This is a new conversation: a reason.");

        var saved = new FileMateRecordStore(_folder).Save(record);

        Assert.False(saved.IsError);
        Assert.Equal(record, new FileMateRecordStore(_folder).Load().Value);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_record_without_an_agent_or_a_conversation_is_read_back_as_it_was()
    {
        _ = new FileMateRecordStore(_folder).Save(new MateRecord(Wanted: false));

        Assert.Equal(new MateRecord(Wanted: false), new FileMateRecordStore(_folder).Load().Value);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_home_that_never_ran_a_mate_has_no_record()
    {
        var loaded = new FileMateRecordStore(Path.Combine(_folder, "none")).Load();

        Assert.False(loaded.IsError);
        Assert.Null(loaded.Value);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_mate_started_before_the_record_existed_reads_as_wanted_with_no_agent()
    {
        File.WriteAllText(Path.Combine(_folder, "mcp.json"), "{}");

        Assert.Equal(new MateRecord(Wanted: true), new FileMateRecordStore(_folder).Load().Value);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_damaged_record_is_an_error_not_a_guess()
    {
        File.WriteAllText(Path.Combine(_folder, "state.json"), "{ not json");

        Assert.Equal("SND-MATE-002", new FileMateRecordStore(_folder).Load().Error.Code);
    }
}
