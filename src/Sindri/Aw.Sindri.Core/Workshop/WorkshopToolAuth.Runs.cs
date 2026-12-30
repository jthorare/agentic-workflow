using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;

namespace Aw.Sindri.Core.Workshop;

public sealed partial class WorkshopToolAuth
{
    /// <summary>Authorizes and triggers or reconciles 'workshop_run' (idempotent by 'op_id', zero auto-merge).</summary>
    /// <param name="caller">Authenticated caller scope.</param>
    /// <param name="input">Run parameters.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The queued or reconciled operation, or an SND-WORKSHOP-* refusal.</returns>
    public async ValueTask<Result<WorkshopRunOperation>> TriggerRun(WorkshopCallerScope caller, WorkshopRunInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var scope = ResolveScope(caller, input.BoardKey);
        if (scope.IsError)
        {
            return scope.Error;
        }

        if (string.IsNullOrWhiteSpace(input.CapsuleKey))
        {
            return SindriErrors.WorkshopInvalidArgument.With("workshop_run requires a non-empty capsule_id");
        }

        var opKey = string.IsNullOrWhiteSpace(input.OperationKey) ? DeriveOperationKey(scope.Value.BoardKey, input) : input.OperationKey.Trim();
        var existing = await store.FindOperation(opKey, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
        {
            return VerifyOperationScope(existing, scope.Value.BoardKey);
        }

        var capsule = await ResolveCapsuleAsync(input.CapsuleKey, scope.Value.BoardKey, cancellationToken).ConfigureAwait(false);
        if (capsule.IsError)
        {
            return capsule.Error;
        }

        var operation = BuildOperation(opKey, scope.Value, input, capsule.Value);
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
        var scope = ResolveScope(caller, boardKey);
        if (scope.IsError)
        {
            return scope.Error;
        }

        if (string.IsNullOrWhiteSpace(operationKey))
        {
            return SindriErrors.WorkshopInvalidArgument.With("workshop_result requires a non-empty op_id");
        }

        var existing = await store.FindOperation(operationKey.Trim(), cancellationToken).ConfigureAwait(false);
        return existing is null
            ? SindriErrors.WorkshopNotFound.With($"operation '{operationKey.Trim()}' was not found")
            : VerifyOperationScope(existing, scope.Value.BoardKey);
    }

    private static Result<WorkshopRunOperation> VerifyOperationScope(WorkshopRunOperation existing, string boardKey) =>
        string.Equals(existing.BoardKey, boardKey, StringComparison.Ordinal)
            ? existing
            : SindriErrors.WorkshopScopeRefused.With($"operation '{existing.OperationKey}' belongs to another board");

    private async ValueTask<Result<WorkshopCapsuleItem?>> ResolveCapsuleAsync(string capsuleKey, string boardKey, CancellationToken cancellationToken)
    {
        var capsule = await store.FindCapsule(capsuleKey, cancellationToken).ConfigureAwait(false);
        return capsule is not null && !string.Equals(capsule.BoardKey, boardKey, StringComparison.Ordinal)
            ? SindriErrors.WorkshopScopeRefused.With($"capsule '{capsuleKey}' belongs to another board")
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
}
