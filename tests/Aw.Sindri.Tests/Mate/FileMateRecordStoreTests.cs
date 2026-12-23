using Aw.Kernel.Testing;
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
}
