using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Features.ListWorktrees;
using Aw.Sindri.Host.Commands;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>How the list's extra fields leave the process (issue 5042): the JSON names the Worktrees page reads, and the line 'sindri worktree list' prints.</summary>
[Lane(TestLane.Unit)]
public sealed class WorktreeListOutputTests
{
    private static readonly WorktreeView _plain = new(WorktreeId: null, "/w/a", "demo", "feat/a", string.Empty, Reclaimable: false, Tracked: false, Dirty: false, Merged: false, Missing: false, string.Empty);

    [Fact]
    public void The_json_names_are_the_ones_the_page_reads()
    {
        var list = new ListWorktreesResponse([_plain with { DiskBytes = 4_294_967_296L, PrState = "open", Session = "claude-code/s-1" }], WorktreeNames.PerRepoCap);

        using var json = JsonDocument.Parse(JsonSerializer.Serialize(list, SliceHarness.Json));

        Assert.Equal(WorktreeNames.PerRepoCap, json.RootElement.GetProperty("cap").GetInt32());
        var row = json.RootElement.GetProperty("worktrees")[0];
        Assert.Equal(4_294_967_296L, row.GetProperty("diskBytes").GetInt64());
        Assert.Equal("open", row.GetProperty("prState").GetString());
        Assert.Equal("claude-code/s-1", row.GetProperty("session").GetString());
    }

    [Fact]
    public void The_line_names_only_what_is_known()
    {
        Assert.Equal("(untracked)  demo  feat/a  /w/a  owner unknown", WorktreeVerbs.One(CliPayload<Contracts.Projects.Http.WorktreeView>.Read(_plain)));
        Assert.Equal("(untracked)  demo  feat/a  /w/a  4GiB  PR open  session claude-code/s-1  owner unknown",
            WorktreeVerbs.One(CliPayload<Contracts.Projects.Http.WorktreeView>.Read(_plain with { DiskBytes = 4_294_967_296L, PrState = "open", Session = "claude-code/s-1" })));
        Assert.Equal("(untracked)  demo  feat/a  /w/a  workflow:fix@1:2/build", WorktreeVerbs.One(CliPayload<Contracts.Projects.Http.WorktreeView>.Read(_plain with { Owner = "workflow:fix@1:2/build" })));
    }
}
