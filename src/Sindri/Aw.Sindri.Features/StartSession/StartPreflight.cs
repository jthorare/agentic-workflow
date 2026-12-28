using System.Buffers;
using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Features.StartSession;

/// <summary>The checks before a start (agents spec §15.8): the repo's folder, the agent in the catalog, installed and signed in, and tmux present. Nothing is made yet.</summary>
/// <param name="approvals">The live profile, for the repo's folder.</param>
/// <param name="catalog">The agent catalog.</param>
/// <param name="checks">Whether the agent is ready and the folder exists.</param>
/// <param name="host">The tmux session host, for the tmux probe.</param>
/// <param name="picker">Takes the agent when the request names none, and says why one can't start.</param>
internal sealed class StartPreflight(IApprovedProfile approvals, IAgentCatalog catalog, IStartChecks checks, ISessionHost host, AgentPicker picker)
{
    internal async ValueTask<Result<StartPlan>> Check(StartSessionRequest request, CancellationToken cancellationToken)
    {
        var repo = await RepoPath(request, cancellationToken).ConfigureAwait(false);
        if (repo.IsError)
        {
            return repo.Error;
        }

        var agent = await Agent(request.Agent, cancellationToken).ConfigureAwait(false);
        if (agent.IsError)
        {
            return agent.Error;
        }

        var facts = await host.Probe(cancellationToken).ConfigureAwait(false);
        return facts.Present
            ? new StartPlan(repo.Value, agent.Value)
            : SindriErrors.AgentStartFailed.With(TmuxProblem.Of(facts.Problem, OperatingSystem.IsMacOS()).Text);
    }

    // the named agent, or the first of the order that can start here
    private async ValueTask<Result<AgentEntry>> Agent(AgentId? named, CancellationToken cancellationToken)
    {
        var pick = named is { } one ? new AgentPick(one, []) : await picker.First(cancellationToken).ConfigureAwait(false);
        if (pick.IsError)
        {
            return SindriErrors.AgentNotReady.With(pick.Error.Message);
        }

        var profile = await approvals.Latest(cancellationToken).ConfigureAwait(false);
        if (profile.IsSuccess && AgentUse.Refusal(profile.Value?.Profile, pick.Value.Agent) is { } outside)
        {
            return SindriErrors.AgentNotReady.With(outside.Message);
        }

        if (catalog.Resolve(pick.Value.Agent) is not { } agent)
        {
            return SindriErrors.AgentNotReady.With($"{pick.Value.Agent.Value} is not in the agent catalog");
        }

        var ready = await checks.Agent(agent, cancellationToken).ConfigureAwait(false);
        return ready is { Installed: true, SignedIn: true }
            ? agent
            : SindriErrors.AgentNotReady.With($"{agent.Label} is {(ready.Installed ? "not signed in" : "not installed")} (fix: {ready.SignInCommand})").WithExtension("command", Text(ready.SignInCommand));   // the form's Copy command button reads it
    }

    private async ValueTask<Result<string>> RepoPath(StartSessionRequest request, CancellationToken cancellationToken)
    {
        var profile = await approvals.Latest(cancellationToken).ConfigureAwait(false);
        var path = profile.IsSuccess ? profile.Value?.Profile.Repos?.FirstOrDefault(r => string.Equals(r.Name, request.Repo.Value, StringComparison.Ordinal))?.Path : null;
        if (path is null)
        {
            return SindriErrors.AgentRepoUnusable.With($"{request.Repo.Value} is not a repo of the profile");
        }

        return checks.FolderExists(path)
            ? path
            : SindriErrors.AgentRepoUnusable.With($"{request.Repo.Value}: the folder {path} is gone");
    }

    private static JsonElement Text(string text)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStringValue(text);
        }

        using var parsed = JsonDocument.Parse(buffer.WrittenMemory);
        return parsed.RootElement.Clone();
    }
}
