using Aw.Hooks.Core.Model;

namespace Aw.Hooks.Core.Ports;

/// <summary>An in-process hook handler executed inside a per-handler fault boundary.</summary>
public interface IHookHandler
{
    /// <summary>Unique handler name (e.g. 'block-destructive').</summary>
    public string Name { get; }

    /// <summary>Deterministic stage in which this handler runs.</summary>
    public HookStage Stage { get; }

    /// <summary>Returns whether this handler applies to <paramref name="envelope"/>.</summary>
    /// <param name="envelope">The normalized hook envelope.</param>
    /// <returns>True when the handler should execute.</returns>
    public bool Handles(HookEnvelope envelope);

    /// <summary>Executes the handler against <paramref name="envelope"/>.</summary>
    /// <param name="envelope">The normalized hook envelope.</param>
    /// <param name="options">Invocation options.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The handler decision.</returns>
    public Task<HookDecision> ExecuteAsync(HookEnvelope envelope, HookExecutionOptions options, CancellationToken cancellationToken);
}
