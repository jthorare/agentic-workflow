using System.Security.Cryptography;
using Aw.Kernel;
using Aw.Sindri.Contracts.Routes;
using Aw.Sindri.Contracts.Sessions.Http;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Sessions;
using ActId = Aw.Sindri.Contracts.Ids.ActId;
using AgentId = Aw.Sindri.Contracts.Ids.AgentId;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri agents start --repo R --agent A [--model M] [--prompt T] [--worktree] [--act-id ID] [--json]' and
/// 'sindri agents worktree remove &lt;actId&gt; [--json]' (agents spec §15.8, A7): clients of POST /sindri/sessions and
/// DELETE /sindri/sessions/{actId}/worktree. They need the control plane and never start it. Exit 0 when started or removed, 1 when the control plane is down or the call was refused, 2 on a usage error.
/// Without --act-id the start makes one (12 characters of 0-9 and a-f). The plain output adds the command that attaches a terminal to the new session.
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="output">Where the verbs write.</param>
internal sealed class AgentStartVerbs(ControlPlaneClient client, Output output)
{
    internal const string StartUsage = "agents start --repo <r> --agent claude-code|codex|antigravity|agy "
        + "[--model <id>] [--prompt <text>] [--worktree] [--act-id <id>] [--json]";
    internal const string RemoveUsage = "agents worktree remove <actId> [--json]";

    internal async Task<int> Start(string[] args, bool json, CancellationToken ct)
    {
        var parsed = ParseStart(args);
        if (parsed.IsError)
        {
            _ = await output.Error(parsed.Error).ConfigureAwait(false);
            return 2;
        }

        var answer = await client.Post<StartSessionRequest, StartedSession>(SindriRoutes.SessionRoot, parsed.Value, ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await Refused(answer.Error).ConfigureAwait(false);
        }

        var started = answer.Value.Value;
        return json
            ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false)
            : await output.Text(StartedText(started), 0).ConfigureAwait(false);
    }

    /// <summary>What a plain start prints: the session, its act id and pane, then the command that attaches a terminal to it.</summary>
    /// <param name="started">The started session.</param>
    /// <returns>The two lines.</returns>
    internal static string StartedText(StartedSession started) =>
        started.Host is { } host
            ? $"started {started.Id.Value} (act id {started.ActId.Value}, pane {host.Pane})\nattach: {TmuxAttachLine.NamedLine(host.Socket, host.Session)}\n"
            : $"started {started.Id.Value} (act id {started.ActId.Value})\n";   // no host is a paired device's answer, and a device runs no CLI

    internal async Task<int> RemoveWorktree(string[] args, bool json, CancellationToken ct)
    {
        if (args is not [{ Length: > 0 } actText] || !Core.Ids.ActId.TryFrom(actText, out var actId))
        {
            _ = await output.Error(SindriErrors.InvalidInput.With("the one argument is the act id of the start (" + RemoveUsage + ")")).ConfigureAwait(false);
            return 2;
        }

        var answer = await client.Delete<RemovedWorktree>($"/sindri/sessions/{Uri.EscapeDataString(actId.Value)}/worktree", ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await Refused(answer.Error).ConfigureAwait(false);
        }

        return json
            ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false)
            : await output.Text($"removed {answer.Value.Value.Path}\n", 0).ConfigureAwait(false);
    }

    /// <summary>A refusal or a control plane that is down exits 1 (agents spec §15.8); only a usage error exits 2.</summary>
    private async Task<int> Refused(Error error)
    {
        _ = await output.Error(error).ConfigureAwait(false);
        return 1;
    }

    private static readonly string[] _valuedFlags = ["--repo", "--agent", "--model", "--prompt", "--act-id"];

    private static Result<StartSessionRequest> ParseStart(string[] args)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var worktree = false;
        for (var i = 0; i < args.Length; i++)
        {
            if (string.Equals(args[i], "--worktree", StringComparison.Ordinal))
            {
                worktree = true;
            }
            else if (_valuedFlags.Contains(args[i], StringComparer.Ordinal) && i + 1 < args.Length)
            {
                values[args[i]] = args[++i];
            }
            else
            {
                return SindriErrors.InvalidInput.With($"'{args[i]}' isn't an argument of this command (or it needs a value): {StartUsage}");
            }
        }

        return StartRequest(values, worktree);
    }

    private static Result<StartSessionRequest> StartRequest(Dictionary<string, string> values, bool worktree)
    {
        if (!values.TryGetValue("--repo", out var repo) || !values.TryGetValue("--agent", out var agent))
        {
            return SindriErrors.InvalidInput.With("--repo and --agent are required: " + StartUsage);
        }

        if (!RepoName.TryFrom(repo, out var repoName))
        {
            return SindriErrors.InvalidInput.With($"'{repo}' is not a repo name");
        }

        if (!Core.Launch.AgentId.TryFrom(agent == "agy" ? "antigravity" : agent, out var agentId))
        {
            return SindriErrors.InvalidInput.With($"'{agent}' is not an agent id");
        }

        var actText = values.GetValueOrDefault("--act-id") ?? Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6));
        return Core.Ids.ActId.TryFrom(actText, out var act)
            ? new StartSessionRequest(Contracts.Ids.RepoName.From(repoName.Value), AgentId.From(agentId.Value),
                values.GetValueOrDefault("--prompt"), worktree, ActId.From(act.Value), values.GetValueOrDefault("--model"))
            : SindriErrors.InvalidInput.With($"'{actText}' is not an act id");
    }
}
