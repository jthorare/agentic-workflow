using Aw.Kernel.Testing;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Boards;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Putting windows a Rex Wall moved back into their sessions (issue 5537), against a scripted `rex`: no real session is touched.</summary>
public sealed class RexCliWallRestoreTests : IDisposable
{
    private static readonly RexWallMove _move = new("blk-1", "sess-a", "win-old", "sess-wall");
    private readonly string _binDir = Path.Combine(Path.GetTempPath(), "aw-rex-restore-" + RealTime.NewGuid().ToString("N"));
    private readonly ScriptedRex _rex = new();

    public RexCliWallRestoreTests()
    {
        _ = Directory.CreateDirectory(_binDir);
        File.WriteAllText(Path.Combine(_binDir, "rex"), "#!/bin/sh\nexit 0\n");
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_binDir, recursive: true);

    [Fact, Trait("Lane", "unit")]
    public async Task A_block_alone_in_its_window_goes_home_with_one_window_move()
    {
        _rex.Inspected = Inspect("sess-wall", "win-wall-1");
        _rex.BlocksInWindow = ["blk-1"];

        var outcome = (await Restore()).Value;

        Assert.Equal([_move], outcome.Restored);
        Assert.Empty(outcome.Failed);
        Assert.Equal(["window move -s sess-wall win-wall-1 --to sess-a"], _rex.Moves);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_block_in_a_shared_wall_window_is_pulled_onto_a_new_window_which_then_goes_home()
    {
        _rex.Inspected = Inspect("sess-wall", "win-grid");
        _rex.BlocksInWindow = ["blk-1", "blk-2"];

        var outcome = (await Restore()).Value;

        Assert.Equal([_move], outcome.Restored);
        Assert.Equal(
            ["window new -s sess-wall --focus=false --json", "block move -s sess-wall blk-1 right blk-anchor --ratio 50", "block close -s sess-wall blk-anchor", "window move -s sess-wall win-new --to sess-a"],
            _rex.Mutations);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_pulled_block_whose_new_window_still_holds_the_anchor_stays_in_the_wall()
    {
        _rex.Inspected = Inspect("sess-wall", "win-grid");
        _rex.BlocksInWindow = ["blk-1", "blk-2"];
        _rex.BlocksInNewWindow = ["blk-anchor", "blk-1"];

        var outcome = (await Restore()).Value;

        Assert.Empty(outcome.Restored);
        Assert.Contains("other blocks", Assert.Single(outcome.Failed).Reason, StringComparison.Ordinal);
        Assert.Empty(_rex.Moves);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_block_already_in_its_original_session_is_home_and_nothing_moves()
    {
        _rex.Inspected = Inspect("sess-a", "win-old");

        var outcome = (await Restore()).Value;

        Assert.Equal([_move], outcome.Restored);
        Assert.Empty(_rex.Mutations);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_closed_block_is_reported_and_not_restored()
    {
        _rex.Inspected = null;

        var outcome = (await Restore()).Value;

        Assert.Empty(outcome.Restored);
        Assert.Contains("gone", Assert.Single(outcome.Failed).Reason, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_block_the_person_moved_elsewhere_is_reported_and_left_alone()
    {
        _rex.Inspected = Inspect("sess-other", "win-x");

        var outcome = (await Restore()).Value;

        Assert.Contains("sess-other", Assert.Single(outcome.Failed).Reason, StringComparison.Ordinal);
        Assert.Empty(_rex.Mutations);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_failed_window_move_is_reported_with_the_session_it_could_not_reach()
    {
        _rex.Inspected = Inspect("sess-wall", "win-wall-1");
        _rex.BlocksInWindow = ["blk-1"];
        _rex.FailWindowMove = true;

        var outcome = (await Restore()).Value;

        Assert.Empty(outcome.Restored);
        Assert.Contains("sess-a", Assert.Single(outcome.Failed).Reason, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_recorded_id_that_looks_like_a_flag_never_reaches_rex()
    {
        var outcome = (await new RexCliWallRestore(_rex, name => name == "PATH" ? _binDir : null, systemFolders: []).Restore([_move with { SourceSession = "-S" }], Token)).Value;

        _ = Assert.Single(outcome.Failed);
        Assert.Empty(_rex.Mutations);
    }

    private ValueTask<Kernel.Result<RexWallRestoreOutcome>> Restore() =>
        new RexCliWallRestore(_rex, name => name == "PATH" ? _binDir : null, systemFolders: []).Restore([_move], Token);

    private static string Inspect(string session, string window) =>
        $$$"""{"session_id":"{{{session}}}","block":{"block_id":"blk-1","flavor":"com.superlogical.terminal.shell","placement":"placed","window_id":"{{{window}}}","owner":"client-app"}}""";

    private sealed class ScriptedRex : IToolRunner
    {
        internal string? Inspected { get; set; }

        internal string[] BlocksInWindow { get; set; } = [];

        /// <summary>What `block ls` lists for the window `window new` made, after the anchor shell closed.</summary>
        internal string[] BlocksInNewWindow { get; set; } = ["blk-1"];

        internal bool FailWindowMove { get; set; }

        /// <summary>Every call that changes Rex, as the words after the global flags.</summary>
        internal List<string> Mutations { get; } = [];

        internal List<string> Moves => [.. Mutations.Where(static m => m.StartsWith("window move", StringComparison.Ordinal))];

        public ToolRun Run(string file, IReadOnlyList<string> arguments, TimeSpan timeout, ToolRunOptions? options = null, CancellationToken cancellationToken = default)
        {
            var args = arguments.SkipWhile(static a => a.StartsWith("--", StringComparison.Ordinal) || a == "3s").ToArray();
            var line = string.Join(' ', args);
            return line switch
            {
                "version" => Ok("rex 1.0.1\n"),
                _ when line.StartsWith("block inspect", StringComparison.Ordinal) => Inspected is { } json ? Ok(json) : Fail(),
                _ when line.StartsWith("block ls -A", StringComparison.Ordinal) => Ok(string.Empty),
                _ when line.StartsWith("block ls -s", StringComparison.Ordinal) => Ok(Listing(line.Contains("-w win-new", StringComparison.Ordinal) ? BlocksInNewWindow : BlocksInWindow)),
                _ when line.StartsWith("window new", StringComparison.Ordinal) => Mutate(line, "{\"window_id\":\"win-new\",\"block_ids\":[\"blk-anchor\"]}"),
                _ when line.StartsWith("window move", StringComparison.Ordinal) && FailWindowMove => Fail(),
                _ => Mutate(line, "ok\n"),
            };
        }

        private static string Listing(string[] blocks) => "{\"blocks\":[" + string.Join(',', blocks.Select(static i => "{\"block_id\":\"" + i + "\"}")) + "]}";

        private ToolRun Mutate(string line, string output)
        {
            Mutations.Add(line);
            return Ok(output);
        }

        private static ToolRun Ok(string output) => new(ToolOutcome.Exited, 0, output, string.Empty);

        private static ToolRun Fail() => new(ToolOutcome.Exited, 1, string.Empty, "no");
    }
}
