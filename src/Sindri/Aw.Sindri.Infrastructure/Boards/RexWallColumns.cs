using System.Globalization;
using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Sessions;

namespace Aw.Sindri.Infrastructure.Boards;

/// <summary>
/// The tmux columns of a Rex Wall. Each block is labelled with the tmux server and session it attaches to, because Rex does not give a block's arguments (only the program's name):
/// a later sync reads the labels and adds only the agents the Wall does not show. A failed step removes the Wall only when this call made it.
/// </summary>
internal sealed class RexWallColumns(RexCli cli)
{
    /// <summary>The Wall after the sync: its session, the targets it shows and the ratios of the splits made now.</summary>
    internal sealed record Wall(string? SessionId, IReadOnlyList<string> Tiled, IReadOnlyList<int> Ratios);

    /// <summary>Adds the missing agents to the Wall in <paramref name="existingId"/>, or makes a new Wall when there is none or the plan says rebuild.</summary>
    internal Result<Wall> Build(RexBinary rex, RexWallSyncPlan plan, string? existingId, CancellationToken cancellationToken)
    {
        if (existingId is not null && !plan.Rebuild)
        {
            return AddMissing(rex, plan, existingId, cancellationToken);
        }

        if (existingId is not null)
        {
            _ = cli.Call(rex, RexWallArgv.KillSession(existingId), standardInput: null, cancellationToken);
        }

        return Make(rex, plan, cancellationToken);
    }

    private Result<Wall> AddMissing(RexBinary rex, RexWallSyncPlan plan, string sid, CancellationToken cancellationToken)
    {
        if (Read(cli.Call(rex, RexArgv.ListSessionBlocks(sid), standardInput: null, cancellationToken)) is not { } shown)
        {
            return Unavailable($"Rex did not say what {plan.SessionName} shows, so nothing was added");
        }

        var missing = plan.TmuxPanes.Where(p => !shown.Labels.Contains(Label(p))).ToList();
        var ratios = RexWallRatios.HorizontalSplits(missing.Count + 1);
        return Split(rex, plan, new Columns(sid, shown.LastBlock, missing, ratios), cancellationToken) is { } failed
            ? failed
            : new Wall(sid, [.. plan.TmuxPanes.Select(static p => p.Target)], ratios);
    }

    private Result<Wall> Make(RexBinary rex, RexWallSyncPlan plan, CancellationToken cancellationToken)
    {
        var first = plan.TmuxPanes[0];
        var created = cli.Call(rex, RexWallArgv.NewSession(plan.SessionName, first.Cwd ?? plan.Cwd, AttachArgv(first)), standardInput: null, cancellationToken);
        var (sid, block) = RexNativeWallTiler.ParseCreatedSession(created);
        if (sid is null)
        {
            return Unavailable($"rex new {plan.SessionName} failed or returned no session_id");
        }

        var ratios = RexWallRatios.HorizontalSplits(plan.TmuxPanes.Count);
        var failed = block is not null && cli.Call(rex, RexWallArgv.RenameBlock(sid, block, Label(first)), standardInput: null, cancellationToken) is not null
            ? Split(rex, plan, new Columns(sid, block, [.. plan.TmuxPanes.Skip(1)], ratios), cancellationToken)
            : Unavailable($"Rex could not label the first pane of {plan.SessionName}");
        if (failed is not null)
        {
            _ = cli.Call(rex, RexWallArgv.KillSession(sid), standardInput: null, cancellationToken);
            return failed;
        }

        return new Wall(sid, [.. plan.TmuxPanes.Select(static p => p.Target)], ratios);
    }

    // Splits one column after the other off the anchor; the error of the first split that fails, else null.
    private Error? Split(RexBinary rex, RexWallSyncPlan plan, Columns columns, CancellationToken cancellationToken)
    {
        var anchor = columns.Anchor;
        for (var i = 0; i < columns.Panes.Count; i++)
        {
            var (pane, ratio) = (columns.Panes[i], columns.Ratios[i]);
            var split = RexWallArgv.SplitRight(new RexColumn(columns.Session, anchor, ratio, pane.Cwd ?? plan.Cwd, Label(pane)), AttachArgv(pane));
            if (ParseFirstBlockId(cli.Call(rex, split, standardInput: null, cancellationToken)) is not { } blockId)
            {
                return Unavailable($"rex split --split=right --ratio {ratio.ToString(CultureInfo.InvariantCulture)} failed for {pane.Target}");
            }

            anchor = blockId;
        }

        return null;
    }

    private static string Label(RexWallPane pane) => $"aw:{(pane.TmuxSocket is { Length: > 0 } socket ? socket : "default")}|{pane.TmuxSession}";

    private static IReadOnlyList<string> AttachArgv(RexWallPane pane) => pane.TmuxSocket switch
    {
        { Length: > 0 } s when s.StartsWith('/') => TmuxAttachLine.Argv(s, pane.TmuxSession!),   // why: ValidatePlan verified TmuxSession
        { Length: > 0 } s => TmuxAttachLine.NamedArgv(s, pane.TmuxSession!),   // why: ValidatePlan verified TmuxSession
        _ => TmuxAttachLine.DefaultArgv(pane.TmuxSession!),   // why: ValidatePlan verified TmuxSession
    };

    // The labels and the last block of the placed blocks (a detached block is not on the Wall), or null when the answer has no `blocks` array.
    private static Shown? Read(string? json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json ?? string.Empty);
            return doc.RootElement.TryGetProperty("blocks", out var blocks) && blocks.ValueKind == JsonValueKind.Array
                ? Placed(blocks)
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static Shown Placed(JsonElement blocks)
    {
        var labels = new HashSet<string>(StringComparer.Ordinal);
        string? last = null;
        foreach (var block in blocks.EnumerateArray().Where(static b => string.Equals(Text(b, "placement"), "placed", StringComparison.Ordinal)))
        {
            _ = labels.Add(Text(block, "label") ?? string.Empty);
            last = Text(block, "block_id") is { } id && RexBlockId.IsValid(id) ? id : last;
        }

        return new Shown(labels, last);
    }

    private static string? Text(JsonElement block, string name) =>
        block.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string? ParseFirstBlockId(string? json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json ?? string.Empty);
            return doc.RootElement.TryGetProperty("block_ids", out var ids) && ids.ValueKind == JsonValueKind.Array
                ? ids.EnumerateArray().Select(static i => i.GetString()).FirstOrDefault(RexBlockId.IsValid)
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static Error Unavailable(string why) => SindriErrors.RexUnavailable.With($"{why} (fix: open the Rex app and ensure `rex` is on PATH)");

    private sealed record Columns(string Session, string? Anchor, IReadOnlyList<RexWallPane> Panes, IReadOnlyList<int> Ratios);

    private sealed record Shown(HashSet<string> Labels, string? LastBlock);
}
