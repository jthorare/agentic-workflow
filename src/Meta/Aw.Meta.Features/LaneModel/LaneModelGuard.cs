using Aw.Kernel;
using Aw.Meta.Core;
using Aw.Meta.Core.Config;
using Aw.Meta.Core.Lanes;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Features.LaneModel;

/// <summary>
/// The refusals before a model switch: an unknown lane (AW-META-016), a model that routing.models.claude-code does not list (AW-META-001),
/// and, as AW-META-031, the meta lane, a lane that isn't Claude Code and a lane with no live Claude session in its pane.
/// </summary>
/// <param name="files">The lane records.</param>
/// <param name="sessions">The session the lane's Claude runs now.</param>
internal sealed class LaneModelGuard(ILaneFiles files, ILaneSessions sessions)
{
    internal static string DefaultResume(string model) => $"continue: your model was switched to {model} after a usage limit; resume exactly where you stopped";

    internal async ValueTask<Result<ModelPlan>> Check(TeamConfig team, LaneModelRequest request, CancellationToken cancellationToken)
    {
        var named = Named(team, request);
        if (named.IsError)
        {
            return named.Error;
        }

        var name = named.Value;
        var record = await files.Record(name, cancellationToken).ConfigureAwait(false);
        if (record.IsError)
        {
            return record.Error;
        }

        if (record.Value is { IsNonClaude: true } other)
        {
            return MetaErrors.ModelSwitchRefused.With($"lane {name} runs {other.Agent?.Agent}: only Claude Code lanes take /model");
        }

        var live = await sessions.Current(team.Team + "-" + name, cancellationToken).ConfigureAwait(false);
        return live.IsError || live.Value is null
            ? MetaErrors.ModelSwitchRefused.With($"lane {name}: no live Claude session found under tmux session {team.Team}-{name} (is the lane up?); nothing was sent")
            : new ModelPlan(team.Team, name, request.Model, request.NoResume ? null : request.Text ?? DefaultResume(request.Model));
    }

    // The lane as the team config spells it, when the model is one the config lists for Claude Code and the lane is not the meta.
    private static Result<string> Named(TeamConfig team, LaneModelRequest request)
    {
        var name = team.Lanes.FirstOrDefault(l => string.Equals(l, request.Lane, StringComparison.OrdinalIgnoreCase));
        if (name is null)
        {
            return MetaErrors.UnknownLane.With($"'{request.Lane}' is not a lane of team {team.Team}");
        }

        var listed = team.Routing.Models.GetValueOrDefault(LaneAgent.ClaudeCode) ?? [];
        if (!listed.Contains(request.Model, StringComparer.Ordinal))
        {
            return MetaErrors.Invalid.With(listed.Count == 0
                ? $"routing.models.{LaneAgent.ClaudeCode} lists no models in the team config, so '{request.Model}' can't be checked"
                : $"'{request.Model}' is not listed in routing.models.{LaneAgent.ClaudeCode}: {string.Join(", ", listed)}");
        }

        // The meta runs this command inside its own turn; /model typed into its own pane would land in the middle of that turn.
        return string.Equals(name, team.MetaLane, StringComparison.OrdinalIgnoreCase)
            ? MetaErrors.ModelSwitchRefused.With($"lane {name} is the meta lane: this command runs inside its turn, so it can't type /model into its own pane; switch it by hand")
            : name;
    }
}
