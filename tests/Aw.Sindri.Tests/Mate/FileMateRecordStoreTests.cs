using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Infrastructure.Mate;
using Aw.Sindri.Testing.Mate;

namespace Aw.Sindri.Tests.Mate;

/// <summary>The Mate's record file (issue 5966): what a start saved is what the next control plane reads, and a home from before the file starts nothing by itself.</summary>
[Lane(TestLane.Unit)]
public sealed class FileMateRecordStoreTests : MateRecordStoreContract, IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("aw-mate-record-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    protected override IMateRecordStore Create() => new FileMateRecordStore(_folder);

    [Fact]
    public void A_mate_started_before_the_record_existed_reads_as_wanted_with_no_agent()
    {
        File.WriteAllText(Path.Combine(_folder, "mcp.json"), "{}");

        Assert.Equal(new MateRecord(Wanted: true), Create().Load().Value);
    }

    [Fact]
    public void A_damaged_record_is_an_error_not_a_guess()
    {
        File.WriteAllText(Path.Combine(_folder, "state.json"), "{ not json");

        Assert.Equal("SND-MATE-002", Create().Load().Error.Code);
    }

    [Fact]
    public void A_record_of_an_older_build_reads_as_a_mate_that_never_changed_its_agent()
    {
        File.WriteAllText(Path.Combine(_folder, "state.json"), """{"wanted":true,"agent":"claude-code","conversation":"0a1b2c3d-0000-4000-8000-00000000000a","note":null}""");

        Assert.Equal(new MateRecord(Wanted: true, AgentId.From("claude-code"), SessionId.From("0a1b2c3d-0000-4000-8000-00000000000a")), Create().Load().Value);
    }
}
