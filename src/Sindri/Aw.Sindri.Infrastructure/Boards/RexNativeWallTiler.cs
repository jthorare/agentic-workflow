using System.Text.Json;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Sessions;

namespace Aw.Sindri.Infrastructure.Boards;

/// <summary>
/// Consolidates live native Rex blocks into one Wall session via `rex window move --to` (keeping every running
/// agent alive) and tiles them in a single window via `rex block move` (1 row for &lt;= 4 panes, 2 equal rows for &gt; 4 panes).
/// Only a window that holds just the requested block is moved: a multi-block window would drag unrelated sibling blocks out of their session
/// (issue 5537; `rex block move` can't cross sessions). A block without an inspectable `window_id`, in a window shared with other blocks or in a window
/// whose blocks can't be listed falls back to focus-only partial sync (`SND-BOARD-006`). Every window it moves is recorded with its original session and window.
/// </summary>
internal sealed class RexNativeWallTiler(RexCli cli)
{
    internal sealed record Result(List<string> Tiled, List<string> External, IReadOnlyList<int> Ratios, IReadOnlyList<RexWallMove>? Moved = null);

    /// <summary>What <see cref="Prepare"/> decided: the panes that can join the Wall, the ones that stay, the Wall session, and the windows <see cref="Finish"/> will move.</summary>
    internal sealed record Prepared(List<string> Unmovable, IReadOnlyList<RexWallMove> Planned)
    {
        internal List<MovableBlock> Movable { get; init; } = [];

        internal string? WallSession { get; init; }

        internal string? Placeholder { get; init; }
    }

    /// <summary>Decides which panes join the Wall and makes the Wall session when none exists. Moves no window yet: the caller records <see cref="Prepared.Planned"/> first.</summary>
    internal Prepared Prepare(RexBinary rex, RexWallSyncPlan plan, string? existingSessionId, CancellationToken cancellationToken)
    {
        var (movable, unmovable) = Partition(rex, plan.ExternalRexPanes, existingSessionId, cancellationToken);
        if (movable.Count == 0)
        {
            return new Prepared(unmovable, []);
        }

        var (wallSid, placeholder) = EnsureWallSession(rex, plan, existingSessionId, cancellationToken);
        if (wallSid is null)
        {
            return new Prepared([.. unmovable, .. movable.Select(static m => m.Block)], []);
        }

        var planned = movable
            .Select(m => m.Facts.Window is { Length: > 0 } window && !string.Equals(m.Facts.Session, wallSid, StringComparison.Ordinal) ? new RexWallMove(m.Block, m.Facts.Session, window, wallSid) : null)
            .OfType<RexWallMove>()
            .ToList();
        return new Prepared(unmovable, planned) { Movable = movable, WallSession = wallSid, Placeholder = placeholder };
    }

    /// <summary>Moves the planned windows into the Wall session and tiles them.</summary>
    internal Result Finish(RexBinary rex, Prepared prepared, CancellationToken cancellationToken)
    {
        var (movable, unmovable) = (prepared.Movable, prepared.Unmovable);
        if (prepared.WallSession is not { } wallSid)
        {
            return new Result([], unmovable, []);
        }

        var moved = MoveWindowsIntoWall(rex, wallSid, movable, cancellationToken);
        // why: a window whose move failed (it closed meanwhile) is still outside the Wall session, so it is external, not tiled.
        var movedBlocks = moved.Select(static m => m.Block).ToHashSet(StringComparer.Ordinal);
        var stranded = movable.Where(m => !string.Equals(m.Facts.Session, wallSid, StringComparison.Ordinal) && !movedBlocks.Contains(m.Block)).ToList();
        if (stranded.Count > 0)
        {
            unmovable.AddRange(stranded.Select(static m => m.Block));
            _ = movable.RemoveAll(stranded.Contains);
        }

        var ratios = ArrangeGrid(rex, wallSid, movable, cancellationToken);
        if (prepared.Placeholder is { Length: > 0 } placeholder)
        {
            _ = cli.Call(rex, RexWallArgv.CloseBlock(wallSid, placeholder), standardInput: null, cancellationToken);
        }

        SelectWallInClient(rex, wallSid, movable, cancellationToken);
        return new Result([.. movable.Select(static m => m.Target)], unmovable, ratios, moved);
    }

    private (List<MovableBlock> Movable, List<string> Unmovable) Partition(RexBinary rex, IReadOnlyList<RexWallPane> panes, string? wallSessionId, CancellationToken cancellationToken)
    {
        var movable = new List<MovableBlock>();
        var unmovable = new List<string>();
        foreach (var pane in panes)
        {
            if (pane.RexBlock is not { Length: > 0 } block)
            {
                continue;
            }

            if (cli.Inspect(rex, block, cancellationToken) is { } facts)
            {
                if (facts.Window is { Length: > 0 } && CanJoinWall(rex, block, facts, wallSessionId, cancellationToken))
                {
                    movable.Add(new MovableBlock(pane.Target, block, facts));
                }
                else
                {
                    unmovable.Add(block);
                    _ = cli.Call(rex, RexArgv.Focus(facts.Session, block), standardInput: null, cancellationToken);
                }
            }
            else
            {
                unmovable.Add(block);
            }
        }

        return (movable, unmovable);
    }

    // A block already in the Wall session needs no move. Any other block moves only when its window holds that block alone: a window with siblings (or one Rex can't list) stays where it is.
    private bool CanJoinWall(RexBinary rex, string block, RexBlockFacts facts, string? wallSessionId, CancellationToken cancellationToken)
    {
        if (string.Equals(facts.Session, wallSessionId, StringComparison.Ordinal))
        {
            return true;
        }

        return facts.Window is { } window
            && cli.WindowBlockIds(rex, facts.Session, window, cancellationToken) is [var only]
            && string.Equals(only, block, StringComparison.Ordinal);
    }

    private (string? SessionId, string? PlaceholderBlock) EnsureWallSession(RexBinary rex, RexWallSyncPlan plan, string? existingSessionId, CancellationToken cancellationToken)
    {
        if (existingSessionId is { Length: > 0 })
        {
            return (existingSessionId, null);
        }

        var created = cli.Call(rex, RexWallArgv.NewEmptySession(plan.SessionName, plan.Cwd), standardInput: null, cancellationToken);
        return ParseCreatedSession(created);
    }

    private List<RexWallMove> MoveWindowsIntoWall(RexBinary rex, string wallSid, List<MovableBlock> movable, CancellationToken cancellationToken)
    {
        var moved = new List<RexWallMove>();
        foreach (var item in movable)
        {
            if (item.Facts.Window is not { Length: > 0 } win || string.Equals(item.Facts.Session, wallSid, StringComparison.Ordinal))
            {
                continue;
            }

            if (cli.Call(rex, RexWallArgv.MoveWindowToSession(item.Facts.Session, win, wallSid), standardInput: null, cancellationToken) is not null)
            {
                moved.Add(new RexWallMove(item.Block, item.Facts.Session, win, wallSid));
            }
        }

        return moved;
    }

    // <= 4 panes: one horizontal row with equal-width ratios. > 4 panes: two balanced rows (top row ceil(N/2), bottom row floor(N/2)).
    private IReadOnlyList<int> ArrangeGrid(RexBinary rex, string wallSid, List<MovableBlock> movable, CancellationToken cancellationToken)
    {
        if (movable.Count <= 1)
        {
            return [];
        }

        var topCount = movable.Count <= 4 ? movable.Count : (movable.Count + 1) / 2;
        var topRatios = TileRow(rex, wallSid, movable.GetRange(0, topCount), cancellationToken);
        if (topCount >= movable.Count)
        {
            return topRatios;
        }

        var bottom = movable.GetRange(topCount, movable.Count - topCount);
        _ = cli.Call(rex, RexWallArgv.MoveBlock(wallSid, bottom[0].Block, "below", movable[0].Block, 50), standardInput: null, cancellationToken);
        _ = TileRow(rex, wallSid, bottom, cancellationToken);
        return topRatios;
    }

    private IReadOnlyList<int> TileRow(RexBinary rex, string wallSid, List<MovableBlock> row, CancellationToken cancellationToken)
    {
        var ratios = RexWallRatios.HorizontalSplits(row.Count);
        var anchor = row[0].Block;
        for (var i = 1; i < row.Count; i++)
        {
            _ = cli.Call(rex, RexWallArgv.MoveBlock(wallSid, row[i].Block, "right", anchor, ratios[i - 1]), standardInput: null, cancellationToken);
            anchor = row[i].Block;
        }

        return ratios;
    }

    private void SelectWallInClient(RexBinary rex, string wallSid, List<MovableBlock> movable, CancellationToken cancellationToken)
    {
        var owner = movable.Select(static m => m.Facts.Owner).FirstOrDefault(static o => o is { Length: > 0 });
        if (owner is { Length: > 0 })
        {
            _ = cli.Call(rex, RexArgv.SelectSession(owner, wallSid, window: null), standardInput: null, cancellationToken);
        }
    }

    internal static (string? SessionId, string? PlaceholderBlock) ParseCreatedSession(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return (null, null);
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (!root.TryGetProperty("session_id", out var sidEl) || sidEl.GetString() is not { } sid || !RexBlockId.IsValid(sid))
            {
                return (null, null);
            }

            return (sid, FirstPlaceholderBlock(root));
        }
        catch (JsonException)
        {
            return (null, null);
        }
    }

    private static string? FirstPlaceholderBlock(JsonElement root)
    {
        if (!root.TryGetProperty("initial_windows", out var wins) || wins.ValueKind != JsonValueKind.Array || wins.GetArrayLength() == 0)
        {
            return null;
        }

        if (!wins[0].TryGetProperty("block_ids", out var blocks) || blocks.ValueKind != JsonValueKind.Array || blocks.GetArrayLength() == 0)
        {
            return null;
        }

        return blocks[0].GetString() is { } blk && RexBlockId.IsValid(blk) ? blk : null;
    }

    internal sealed record MovableBlock(string Target, string Block, RexBlockFacts Facts);
}
