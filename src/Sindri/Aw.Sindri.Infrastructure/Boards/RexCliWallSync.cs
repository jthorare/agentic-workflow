using System.Globalization;
using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Sessions;

namespace Aw.Sindri.Infrastructure.Boards;

/// <summary>
/// Direct horizontal Rex Wall sync over the `rex` CLI (boards spec PR 12, R5-06, DevEx-M2):
/// calls `rex` directly on a safe PATH (never `aw-meta-launch --viewer rex`), validates every session/socket/block id
/// against <see cref="RexBlockId"/> (rejecting `-S`, `-C`, `..`), probes `rex version`, creates `&lt;board&gt;-wall` via `rex new`
/// and tiles remaining tmux panes via iterative `rex split --split=right --ratio round(100*remaining/(remaining+1))`,
/// building each pane's tmux attach argv via <see cref="TmuxAttachLine"/> (data passed to Rex, never executed directly by Sindri).
/// External non-tmux Rex blocks (`rexBlock != null, tmux == null`) are listed/focused separately and surface partial-sync `SND-BOARD-006`.
/// </summary>
internal sealed class RexCliWallSync(IToolRunner runner, Func<string, string?> environment, IReadOnlyList<string>? systemFolders = null) : IRexWallSync
{
    private readonly RexCli _cli = new(runner, environment, systemFolders);
    private readonly RexNativeWallTiler _nativeTiler = new(new RexCli(runner, environment, systemFolders));

    /// <inheritdoc/>
    public async ValueTask<Result<RexWallSyncOutcome>> Sync(RexWallSyncPlan plan, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (ValidatePlan(plan) is { } invalid)
        {
            return invalid;
        }

        var rex = _cli.Locate();
        if (rex is null)
        {
            return Unavailable("rex is not installed (fix: install the Rex app and its CLI)");
        }

        if (!_cli.Answers(rex, cancellationToken))
        {
            return Unavailable("the Rex server did not answer `rex version`");
        }

        return await Execute(rex, plan, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<RexWallSyncOutcome>> Execute(RexBinary rex, RexWallSyncPlan plan, CancellationToken cancellationToken)
    {
        var existingId = FindSessionId(rex, plan.SessionName, cancellationToken);
        var ratios = RexWallRatios.HorizontalSplits(plan.TmuxPanes.Count);
        var tiled = new List<string>(plan.TmuxPanes.Count + plan.ExternalRexPanes.Count);

        if (plan.TmuxPanes.Count > 0)
        {
            var buildResult = BuildHorizontalWall(rex, plan, existingId, cancellationToken);
            if (buildResult.IsError)
            {
                return buildResult.Error;
            }

            tiled.AddRange(buildResult.Value);
            existingId ??= FindSessionId(rex, plan.SessionName, cancellationToken);
        }

        var prepared = _nativeTiler.Prepare(rex, plan, existingId, cancellationToken);
        if (plan.BeforeMoves is { } record && prepared.Planned.Count > 0)
        {
            // why: the origin of every window is on the ledger before the first one leaves its session; a failed write stops the sync with nothing moved.
            var written = await record(prepared.Planned, cancellationToken).ConfigureAwait(false);
            if (written.IsError)
            {
                return written.Error;
            }
        }

        var native = _nativeTiler.Finish(rex, prepared, cancellationToken);
        tiled.AddRange(native.Tiled);
        var finalRatios = plan.TmuxPanes.Count > 1 ? ratios : native.Ratios;
        string? warnCode = null;
        string? warnDetail = null;
        if (native.External.Count > 0)
        {
            warnCode = SindriErrors.RexWallPartialSync.Code;
            warnDetail = $"External non-tmux Rex block(s) left where they are (no window of their own, or a window shared with other blocks) and not tiled into {plan.SessionName}: {string.Join(", ", native.External)}";
        }

        return new RexWallSyncOutcome(plan.SessionName, tiled, native.External, finalRatios, warnCode, warnDetail) { Moved = native.Moved };
    }

    private Result<List<string>> BuildHorizontalWall(RexBinary rex, RexWallSyncPlan plan, string? existingId, CancellationToken cancellationToken)
    {
        if (existingId is not null && !plan.Rebuild)
        {
            return plan.TmuxPanes.Select(static p => p.Target).ToList();
        }

        if (existingId is not null && plan.Rebuild)
        {
            _ = _cli.Call(rex, RexWallArgv.KillSession(existingId), standardInput: null, cancellationToken);
        }

        var first = plan.TmuxPanes[0];
        var firstOut = _cli.Call(rex, RexWallArgv.NewSession(plan.SessionName, first.Cwd ?? plan.Cwd, AttachArgv(first)), standardInput: null, cancellationToken);
        if (ParseSessionId(firstOut) is not { } sid)
        {
            return Unavailable($"rex new {plan.SessionName} failed or returned no session_id");
        }

        return SplitRemaining(rex, plan, sid, cancellationToken);
    }

    private Result<List<string>> SplitRemaining(RexBinary rex, RexWallSyncPlan plan, string sid, CancellationToken cancellationToken)
    {
        var ratios = RexWallRatios.HorizontalSplits(plan.TmuxPanes.Count);
        var tiled = new List<string>(plan.TmuxPanes.Count) { plan.TmuxPanes[0].Target };
        string? anchor = null;
        for (var i = 1; i < plan.TmuxPanes.Count; i++)
        {
            var pane = plan.TmuxPanes[i];
            var splitOut = _cli.Call(rex, RexWallArgv.SplitRight(sid, anchor, ratios[i - 1], pane.Cwd ?? plan.Cwd, AttachArgv(pane)), standardInput: null, cancellationToken);
            if (ParseFirstBlockId(splitOut) is not { } blockId)
            {
                _ = _cli.Call(rex, RexWallArgv.KillSession(sid), standardInput: null, cancellationToken);
                return Unavailable($"rex split --split=right --ratio {ratios[i - 1].ToString(CultureInfo.InvariantCulture)} failed for {pane.Target}");
            }

            anchor = blockId;
            tiled.Add(pane.Target);
        }

        return tiled;
    }

    private string? FindSessionId(RexBinary rex, string label, CancellationToken cancellationToken)
    {
        if (_cli.Call(rex, RexWallArgv.ListSessions(), standardInput: null, cancellationToken) is not { } json)
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("sessions", out var sessions) || sessions.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            foreach (var entry in sessions.EnumerateArray())
            {
                if (entry.TryGetProperty("label", out var l) && string.Equals(l.GetString(), label, StringComparison.OrdinalIgnoreCase)
                    && entry.TryGetProperty("session_id", out var id) && id.GetString() is { } sid && RexBlockId.IsValid(sid))
                {
                    return sid;
                }
            }
        }
        catch (JsonException)
        {
            return null;
        }

        return null;
    }

    private static Error? ValidatePlan(RexWallSyncPlan plan)
    {
        if (!RexBlockId.IsValid(plan.SessionName))
        {
            return SindriErrors.InvalidInput.With($"invalid Rex session name '{plan.SessionName}'");
        }

        if (string.IsNullOrWhiteSpace(plan.Cwd) || plan.Cwd.StartsWith('-'))
        {
            return SindriErrors.InvalidInput.With("invalid working directory for Rex wall sync");
        }

        return plan.TmuxPanes.Select(ValidateTmuxPane).FirstOrDefault(static e => e is not null)
            ?? plan.ExternalRexPanes.Select(ValidateExternalPane).FirstOrDefault(static e => e is not null);
    }

    private static Error? ValidateTmuxPane(RexWallPane pane) =>
        !RexBlockId.IsValid(pane.TmuxSession)
            ? SindriErrors.InvalidInput.With($"invalid tmux session id '{pane.TmuxSession}'")
            : pane.TmuxSocket is { Length: > 0 } socket && !ValidSocket(socket)
                ? SindriErrors.InvalidInput.With($"invalid tmux socket '{socket}'")
                : pane.Cwd is not null && (string.IsNullOrWhiteSpace(pane.Cwd) || pane.Cwd.StartsWith('-'))
                    ? SindriErrors.InvalidInput.With("invalid working directory for Rex wall pane")
                    : null;

    private static Error? ValidateExternalPane(RexWallPane pane) =>
        !RexBlockId.IsValid(pane.RexBlock)
            ? SindriErrors.InvalidInput.With($"invalid Rex block id '{pane.RexBlock}'")
            : null;

    private static bool ValidSocket(string socket) =>
        socket.StartsWith('/')
            ? !socket.Split('/').Contains("..", StringComparer.Ordinal)
            : RexBlockId.IsValid(socket);

    private static IReadOnlyList<string> AttachArgv(RexWallPane pane) => pane.TmuxSocket switch
    {
        { Length: > 0 } s when s.StartsWith('/') => TmuxAttachLine.Argv(s, pane.TmuxSession!),   // why: ValidatePlan verified TmuxSession
        { Length: > 0 } s => TmuxAttachLine.NamedArgv(s, pane.TmuxSession!),   // why: ValidatePlan verified TmuxSession
        _ => TmuxAttachLine.DefaultArgv(pane.TmuxSession!),   // why: ValidatePlan verified TmuxSession
    };

    private static string? ParseSessionId(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.TryGetProperty("session_id", out var sid) && sid.GetString() is { } value && RexBlockId.IsValid(value) ? value : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? ParseFirstBlockId(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("block_ids", out var ids) || ids.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            foreach (var item in ids.EnumerateArray())
            {
                if (item.GetString() is { } value && RexBlockId.IsValid(value))
                {
                    return value;
                }
            }

            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static Error Unavailable(string why) => SindriErrors.RexUnavailable.With($"{why} (fix: open the Rex app and ensure `rex` is on PATH)");
}
