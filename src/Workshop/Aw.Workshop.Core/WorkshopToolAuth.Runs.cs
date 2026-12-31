using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;

namespace Aw.Workshop.Core;

public sealed partial class WorkshopToolAuth
{
    /// <summary>Authorizes and triggers or reconciles 'workshop_run' (atomically idempotent by 'op_id', zero auto-merge).</summary>
    /// <param name="caller">Authenticated caller scope.</param>
    /// <param name="input">Run parameters.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The queued or reconciled operation, or an SND-WORKSHOP-* refusal.</returns>
    public async ValueTask<Result<WorkshopRunOperation>> TriggerRun(WorkshopCallerScope caller, WorkshopRunInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var scope = await ResolveAuthorizedScopeAsync(caller, input.BoardKey, cancellationToken).ConfigureAwait(false);
        if (scope.IsError)
        {
            return scope.Error;
        }

        if (string.IsNullOrWhiteSpace(input.CapsuleKey))
        {
            return WorkshopErrors.WorkshopInvalidArgument.With("workshop_run requires a non-empty capsule_id");
        }

        var capsule = await ResolveCapsuleAsync(caller, input.CapsuleKey, scope.Value.BoardKey, cancellationToken).ConfigureAwait(false);
        if (capsule.IsError)
        {
            return capsule.Error;
        }

        var opKey = string.IsNullOrWhiteSpace(input.OperationKey) ? DeriveOperationKey(scope.Value.BoardKey, input) : input.OperationKey.Trim();
        var operation = BuildOperation(opKey, scope.Value, input, capsule.Value);
        // why: QueueOperation atomically checks existing op_id under its lock to prevent TOCTOU races
        return await store.QueueOperation(operation, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Authorizes and reads a durable 'workshop_run' operation via 'workshop_result'.</summary>
    /// <param name="caller">Authenticated caller scope.</param>
    /// <param name="boardKey">Optional board override.</param>
    /// <param name="operationKey">Durable operation key ('op_id').</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The operation record or an SND-WORKSHOP-* refusal.</returns>
    public async ValueTask<Result<WorkshopRunOperation>> ReadResult(
        WorkshopCallerScope caller,
        string? boardKey,
        string operationKey,
        CancellationToken cancellationToken)
    {
        var scope = await ResolveAuthorizedScopeAsync(caller, boardKey, cancellationToken).ConfigureAwait(false);
        if (scope.IsError)
        {
            return scope.Error;
        }

        if (string.IsNullOrWhiteSpace(operationKey))
        {
            return WorkshopErrors.WorkshopInvalidArgument.With("workshop_result requires a non-empty op_id");
        }

        var existing = await store.FindOperation(operationKey.Trim(), cancellationToken).ConfigureAwait(false);
        if (existing.IsError)
        {
            return existing.Error;
        }

        return existing.Value is null
            ? WorkshopErrors.WorkshopNotFound.With($"operation '{operationKey.Trim()}' was not found")
            : VerifyOperationScope(caller, existing.Value, scope.Value.BoardKey);
    }

    private static Result<WorkshopRunOperation> VerifyOperationScope(WorkshopCallerScope caller, WorkshopRunOperation existing, string boardKey) =>
        string.Equals(existing.BoardKey, boardKey, StringComparison.Ordinal) && RepoMatchesCaller(caller, existing.RepoKey)
            ? existing
            : WorkshopErrors.WorkshopScopeRefused.With($"operation '{existing.OperationKey}' belongs to another board or repo");

    private async ValueTask<Result<WorkshopCapsuleItem?>> ResolveCapsuleAsync(WorkshopCallerScope caller, string capsuleKey, string boardKey, CancellationToken cancellationToken)
    {
        var capsuleResult = await store.FindCapsule(capsuleKey, cancellationToken).ConfigureAwait(false);
        if (capsuleResult.IsError)
        {
            return capsuleResult.Error;
        }

        var capsule = capsuleResult.Value;
        return capsule is not null && (!string.Equals(capsule.BoardKey, boardKey, StringComparison.Ordinal) || !RepoMatchesCaller(caller, capsule.RepoKey))
            ? WorkshopErrors.WorkshopScopeRefused.With($"capsule '{capsuleKey}' belongs to another board or repo")
            : capsule;
    }

    private WorkshopRunOperation BuildOperation(string opKey, ResolvedScope scope, WorkshopRunInput input, WorkshopCapsuleItem? capsule) =>
        new(
            opKey,
            scope.BoardKey,
            capsule?.RepoKey ?? scope.RepoKey,
            input.CapsuleKey.Trim(),
            string.IsNullOrWhiteSpace(input.BaseRef) ? "base" : input.BaseRef.Trim(),
            string.IsNullOrWhiteSpace(input.HeadRef) ? "head" : input.HeadRef.Trim(),
            capsule?.CheckDigest ?? string.Empty,
            input.MissionKey,
            input.StageTag,
            input.AcceptanceKey,
            "queued",
            AutoMergeAllowed: false,
            Verdict: null,
            clock.GetUtcNow());

    private string DeriveOperationKey(string boardKey, WorkshopRunInput input)
    {
        var material = string.Create(
            CultureInfo.InvariantCulture,
            $"{boardKey}\0{input.CapsuleKey}\0{input.BaseRef}\0{input.HeadRef}\0{clock.GetUtcNow().ToUnixTimeMilliseconds()}");
        return "op_" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(material)))[..16];
    }

    private async ValueTask<Result<ResolvedScope>> ResolveAuthorizedScopeAsync(WorkshopCallerScope caller, string? requestedBoard, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        var boardResult = ResolveBoardName(caller, requestedBoard);
        if (boardResult.IsError)
        {
            return boardResult.Error;
        }

        var board = boardResult.Value;
        var boardRepoResult = await store.FindBoardRepo(board, cancellationToken).ConfigureAwait(false);
        if (boardRepoResult.IsError)
        {
            return boardRepoResult.Error;
        }

        if (boardRepoResult.Value is { } ownerRepo && !RepoMatchesCaller(caller, ownerRepo))
        {
            return WorkshopErrors.WorkshopScopeRefused.With($"board '{board}' belongs to repo '{ownerRepo}', outside caller repo '{caller.RepoKey}'");
        }

        var fallbackRepo = string.IsNullOrWhiteSpace(caller.RepoKey) ? board : caller.RepoKey.Trim();
        return new ResolvedScope(board, boardRepoResult.Value ?? fallbackRepo);
    }

    private static Result<string> ResolveBoardName(WorkshopCallerScope caller, string? requestedBoard)
    {
        var requested = string.IsNullOrWhiteSpace(requestedBoard) ? null : requestedBoard.Trim();
        var pinned = string.IsNullOrWhiteSpace(caller.BoardKey) ? null : caller.BoardKey.Trim();
        if (pinned is not null && requested is not null && !string.Equals(pinned, requested, StringComparison.Ordinal))
        {
            return WorkshopErrors.WorkshopScopeRefused.With($"caller is scoped to board '{pinned}' and cannot access board '{requested}'");
        }

        return requested ?? pinned ?? (string.IsNullOrWhiteSpace(caller.RepoKey) ? "default" : caller.RepoKey.Trim());
    }

    private static bool RepoMatchesCaller(WorkshopCallerScope caller, string resourceRepo) =>
        string.IsNullOrWhiteSpace(caller.RepoKey)
        || string.Equals(caller.RepoKey.Trim(), resourceRepo, StringComparison.Ordinal);

    private async ValueTask<Error?> RequireAgentReadAsync(string repoKey, CancellationToken cancellationToken)
    {
        var enabled = await store.IsAgentReadEnabled(repoKey, cancellationToken).ConfigureAwait(false);
        if (enabled.IsError)
        {
            return enabled.Error;
        }

        return enabled.Value
            ? null
            : WorkshopErrors.WorkshopAgentReadDisabled.With(
                $"workshop_agent_read is false for '{repoKey}' (reads stay off by default until explicitly enabled)");
    }

    private readonly record struct ResolvedScope(string BoardKey, string RepoKey);
}
