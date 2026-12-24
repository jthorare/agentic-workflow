using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.BugFix.Core.Errors;
using Aw.BugFix.Core.Model;
using Aw.BugFix.Features.AdvanceReproduce;
using Aw.BugFix.Host;
using Aw.Kernel;
using Aw.Kernel.Json;

namespace Aw.BugFix.Tests.Slices;

/// <summary>advance reproduce --red-base: the commit a stacked red was cut from, checked against the baseline and kept in the state (#5313).</summary>
public sealed class RedBaseTests : IDisposable
{
    private const string Lower = "/wt/lower";

    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(BugFixJsonContext.Default);

    private readonly World _w = new();

    public void Dispose() => _w.Dispose();

    [Fact, Trait("Lane", "unit")]
    public async Task A_branch_name_is_stored_as_the_commit_it_named_then()
    {
        var evidence = await StackedRed();

        _ = World.Ok(await Reproduce(evidence, "lower"));
        LowerMovesOn();

        Assert.Equal(_w.Base, _w.Now.Baseline?.RedBase);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Without_the_option_no_base_is_stored()
    {
        var evidence = await StackedRed();

        _ = World.Ok(await Reproduce(evidence, redBase: null));

        Assert.NotNull(_w.Now.Baseline);
        Assert.Null(_w.Now.Baseline?.RedBase);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_branch_that_moved_on_is_refused_and_the_message_names_the_commit_to_type()
    {
        var evidence = await StackedRed();
        LowerMovesOn();

        var error = World.Refused(await Reproduce(evidence, "lower"), BugFixErrors.RedBaseRefused);

        Assert.Contains($"--red-base {_w.Base}", error.Message, StringComparison.Ordinal);
        Assert.Equal(Phase.Investigate, _w.Now.Phase);
        Assert.Null(_w.Now.Baseline);
        _ = World.Ok(await Reproduce(evidence, _w.Base));   // what the message says to type is accepted
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("no-such-branch", "names no commit")]
    [InlineData("main", "is the baseline commit itself")]
    public async Task A_revision_that_is_no_commit_or_the_baseline_itself_is_refused(string redBase, string reason)
    {
        var evidence = await StackedRed();

        var error = World.Refused(await Reproduce(evidence, redBase), BugFixErrors.RedBaseRefused);

        Assert.Contains(reason, error.Message, StringComparison.Ordinal);
        Assert.Equal(Phase.Investigate, _w.Now.Phase);
    }

    // A guard: a state file written before the field existed keeps reading, as a red with no base named.
    [Fact, Trait("Lane", "unit")]
    public async Task A_state_file_without_a_red_base_still_reads()
    {
        await _w.Reproduced();
        var old = JsonNode.Parse(JsonSerializer.Serialize(_w.Now, _json))!; // why: Parse returns null only for the JSON text "null".
        Assert.True(old["baseline"]!.AsObject().Remove("redBase"), "state.json baseline has no redBase"); // why: Reproduced froze a baseline.

        var read = JsonSerializer.Deserialize<BugFixState>(old.ToJsonString(), _json);

        Assert.Equal(_w.Base, read?.Baseline?.Commit);
        Assert.Null(read?.Baseline?.RedBase);
    }

    // The red is one commit on top of the branch "lower", which stands at the world's first commit. Returns the failing run.
    private async Task<string> StackedRed()
    {
        _w.Repos.AddWorktree(Lower, "lower", _w.Base);
        _w.Repos.Write($"{World.Repo}/src/wiring.ts", "wired\n");
        _ = _w.Repos.Commit(World.Repo);
        await _w.Investigated();
        return World.Ok(await _w.TestRun()).Evidence;
    }

    private void LowerMovesOn()
    {
        _w.Repos.Write($"{Lower}/src/lower.ts", "a review fix\n");
        _ = _w.Repos.Commit(Lower);
    }

    private Task<Result<AdvanceReproduceResponse>> Reproduce(string evidence, string? redBase) =>
        _w.Run<AdvanceReproduceRequest, AdvanceReproduceResponse>(new AdvanceReproduceRequest(World.State, evidence, World.Check, World.Repo, redBase));
}
