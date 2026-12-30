using Aw.Kernel;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// Composes multiple <see cref="IAgentTrust"/> adapters: <see cref="TrustFor"/> routes a launch to only the launched agent's adapter
/// so one CLI's config never blocks or pollutes another, <see cref="Trust"/> rolls back newly added entries if a later adapter fails
/// or cancels, and <see cref="Untrust"/> cleans every adapter on worktree removal.
/// </summary>
/// <param name="adapters">The adapters to run in order.</param>
internal sealed class CompositeAgentTrust(params IAgentTrust[] adapters) : IAgentTrust
{
    /// <summary>Trusts <paramref name="directory"/> only in the adapter matching <paramref name="entry"/>.</summary>
    internal ValueTask<Result<Unit>> TrustFor(AgentEntry entry, string directory, CancellationToken cancellationToken)
    {
        var matched = adapters.FirstOrDefault(a => Matches(entry, a));
        return matched is null
            ? ValueTask.FromResult(Results.Ok())
            : matched.Trust(directory, cancellationToken);
    }

    /// <inheritdoc/>
    public async ValueTask<Result<Unit>> Trust(string directory, CancellationToken cancellationToken)
    {
        var added = new List<IAgentTrust>();
        try
        {
            foreach (var adapter in adapters)
            {
                var result = await TrustTracking(adapter, directory, cancellationToken).ConfigureAwait(false);
                if (result.IsError)
                {
                    await Rollback(added, directory).ConfigureAwait(false);
                    return result.Error;
                }

                if (result.Value)
                {
                    added.Add(adapter);
                }
            }

            return Results.Ok();
        }
        catch (OperationCanceledException)
        {
            await Rollback(added, directory).ConfigureAwait(false);
            throw;
        }
    }

    /// <inheritdoc/>
    public async ValueTask<Result<Unit>> Untrust(string directory, CancellationToken cancellationToken)
    {
        Error? first = null;
        foreach (var adapter in adapters)
        {
            var result = await adapter.Untrust(directory, cancellationToken).ConfigureAwait(false);
            if (result.IsError && first is null)
            {
                first = result.Error;
            }
        }

        return first ?? Results.Ok();
    }

    private static bool Matches(AgentEntry entry, IAgentTrust adapter) => adapter switch
    {
        ClaudeCodeTrust => string.Equals(entry.Id.Value, "claude-code", StringComparison.Ordinal) || entry.PolicyForm == PolicyForm.ClaudeSettingsFile,
        AntigravityTrust => string.Equals(entry.Id.Value, "antigravity", StringComparison.Ordinal) || entry.PolicyForm == PolicyForm.Antigravity,
        _ => true,
    };

    private static async ValueTask<Result<bool>> TrustTracking(IAgentTrust adapter, string directory, CancellationToken cancellationToken)
    {
        if (adapter is ClaudeCodeTrust claude)
        {
            return await claude.TrustAdded(directory, cancellationToken).ConfigureAwait(false);
        }

        if (adapter is AntigravityTrust agy)
        {
            return await agy.TrustAdded(directory, cancellationToken).ConfigureAwait(false);
        }

        var result = await adapter.Trust(directory, cancellationToken).ConfigureAwait(false);
        return result.IsError ? result.Error : Results.Success(value: true);
    }

    private static async ValueTask Rollback(List<IAgentTrust> added, string directory)
    {
        for (var i = added.Count - 1; i >= 0; i--)
        {
            _ = await added[i].Untrust(directory, CancellationToken.None).ConfigureAwait(false);
        }
    }
}
