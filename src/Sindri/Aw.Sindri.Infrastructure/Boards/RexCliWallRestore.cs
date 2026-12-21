using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Sessions;

namespace Aw.Sindri.Infrastructure.Boards;

/// <summary>
/// Puts windows a Rex Wall sync moved back into the sessions they came from (issue 5537), over the `rex` CLI. The Wall tiles blocks next to each other, which merges their windows,
/// so a block that shares a window is first pulled onto a fresh window (`rex window new`, `rex block move`, close the new window's shell) and that window then moves home
/// (`rex window move --to`). Every id is checked with <see cref="RexBlockId"/> before it reaches an argument list. A block that can't go back is reported with its reason.
/// </summary>
internal sealed class RexCliWallRestore(IToolRunner runner, Func<string, string?> environment, IReadOnlyList<string>? systemFolders = null) : IRexWallRestore
{
    private readonly RexCli _cli = new(runner, environment, systemFolders);

    /// <inheritdoc/>
    public ValueTask<Result<RexWallRestoreOutcome>> Restore(IReadOnlyList<RexWallMove> moves, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(moves);
        var rex = _cli.Locate();
        if (rex is null || !_cli.Answers(rex, cancellationToken))
        {
            return ValueTask.FromResult<Result<RexWallRestoreOutcome>>(SindriErrors.RexUnavailable.With("Rex did not answer (fix: open the Rex app and ensure `rex` is on PATH)"));
        }

        var restored = new List<RexWallMove>();
        var failed = new List<RexWallRestoreFailure>();
        foreach (var move in moves)
        {
            var why = RestoreOne(rex, move, cancellationToken);
            if (why is null)
            {
                restored.Add(move);
            }
            else
            {
                failed.Add(new RexWallRestoreFailure(move, why));
            }
        }

        return ValueTask.FromResult<Result<RexWallRestoreOutcome>>(new RexWallRestoreOutcome(restored, failed));
    }

    // null: the block is home. Otherwise why it is not.
    private string? RestoreOne(RexBinary rex, RexWallMove move, CancellationToken cancellationToken)
    {
        if (!RexBlockId.IsValid(move.Block) || !RexBlockId.IsValid(move.SourceSession) || !RexBlockId.IsValid(move.WallSession))
        {
            return "the recorded ids are not valid Rex ids";
        }

        if (_cli.Inspect(rex, move.Block, cancellationToken) is not { } facts)
        {
            return "the block is gone (closed since the wall moved it)";
        }

        if (string.Equals(facts.Session, move.SourceSession, StringComparison.Ordinal))
        {
            return null;
        }

        if (!string.Equals(facts.Session, move.WallSession, StringComparison.Ordinal))
        {
            return $"the block is now in session {facts.Session}, not in the wall";
        }

        return facts.Window is not { Length: > 0 } window
            ? "Rex gave no window for the block"
            : MoveHome(rex, move, window, cancellationToken);
    }

    private string? MoveHome(RexBinary rex, RexWallMove move, string window, CancellationToken cancellationToken)
    {
        if (_cli.WindowBlockIds(rex, move.WallSession, window, cancellationToken) is not { } blocks)
        {
            return "Rex could not list the blocks of the block's window";
        }

        var target = window;
        if (blocks.Count != 1 || !string.Equals(blocks[0], move.Block, StringComparison.Ordinal))
        {
            if (PullOntoNewWindow(rex, move, cancellationToken) is not { } own)
            {
                return "Rex would not pull the block out of the shared wall window";
            }

            // why: the move below must carry this block alone; when the anchor shell didn't close, the window holds two blocks and stays in the wall.
            if (_cli.WindowBlockIds(rex, move.WallSession, own, cancellationToken) is not [var only] || !string.Equals(only, move.Block, StringComparison.Ordinal))
            {
                return "the block's new window holds other blocks too, so it stays in the wall";
            }

            target = own;
        }

        return _cli.Call(rex, RexWallArgv.MoveWindowToSession(move.WallSession, target, move.SourceSession), standardInput: null, cancellationToken) is null
            ? $"`rex window move` to {move.SourceSession} failed (does the session still exist?)"
            : null;
    }

    private string? PullOntoNewWindow(RexBinary rex, RexWallMove move, CancellationToken cancellationToken)
    {
        if (ParseNewWindow(_cli.Call(rex, RexWallArgv.NewWindow(move.WallSession), standardInput: null, cancellationToken)) is not { } created)
        {
            return null;
        }

        var pulled = _cli.Call(rex, RexWallArgv.MoveBlock(move.WallSession, move.Block, "right", created.Block, 50), standardInput: null, cancellationToken) is not null;
        _ = _cli.Call(rex, RexWallArgv.CloseBlock(move.WallSession, created.Block), standardInput: null, cancellationToken);   // why: the new window's own shell was only the anchor
        return pulled ? created.Window : null;
    }

    private static (string Window, string Block)? ParseNewWindow(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (!root.TryGetProperty("window_id", out var window) || window.GetString() is not { } windowId || !RexBlockId.IsValid(windowId)
                || !root.TryGetProperty("block_ids", out var blocks) || blocks.ValueKind != JsonValueKind.Array || blocks.GetArrayLength() == 0
                || blocks[0].GetString() is not { } blockId || !RexBlockId.IsValid(blockId))
            {
                return null;
            }

            return (windowId, blockId);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
