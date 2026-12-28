using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Gateway;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Features.MintGatewayToken;

/// <summary>
/// Mints a gateway token for a person or an agent session (SND-AUTH-002 otherwise). The profile must turn the gateway on (SND-GATEWAY-001), and the directory must sit inside a profiled repo (SND-GATEWAY-002);
/// the token is scoped to that repo and lives <see cref="Lifetime"/>. Every request that reaches the service appends 'gateway.token.minted' (the actor in the envelope, the repo or directory and the code in the payload, never the token).
/// </summary>
/// <param name="callers">The caller.</param>
/// <param name="approvals">The live profile.</param>
/// <param name="locator">Which repo a directory belongs to.</param>
/// <param name="tokens">The token store.</param>
/// <param name="held">The lease this process holds.</param>
/// <param name="ledger">Appends the audit row.</param>
/// <param name="events">Builds the entry.</param>
internal sealed class MintGatewayTokenService(ICallerContextAccessor callers, IApprovedProfile approvals, IRepoLocator locator, IGatewayTokens tokens, HeldLease held, ILedgerStore ledger, EventFactory events)
    : IService<MintGatewayTokenRequest, MintGatewayTokenResponse>
{
    /// <summary>How long a token works.</summary>
    internal static readonly TimeSpan Lifetime = TimeSpan.FromHours(1);

    public async ValueTask<Result<MintGatewayTokenResponse>> Handle(MintGatewayTokenRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var outcome = await Mint(request, cancellationToken).ConfigureAwait(false);
        var audited = await Audit(outcome.IsSuccess ? outcome.Value.Repo : request.Pwd, outcome.IsError ? outcome.Error.Code : "ok", cancellationToken).ConfigureAwait(false);
        return audited.IsError ? audited.Error : outcome;
    }

    private async ValueTask<Result<MintGatewayTokenResponse>> Mint(MintGatewayTokenRequest request, CancellationToken cancellationToken)
    {
        if (OwnerCaller.Refusal(callers, "Minting a gateway token") is { } refused)
        {
            return refused;
        }

        var approved = await approvals.Latest(cancellationToken).ConfigureAwait(false);
        if (approved.IsError)
        {
            return approved.Error;
        }

        if (approved.Value is not { } loaded || !HarnessProfileSettings.GatewayEnabled(loaded.Profile.Harness))
        {
            return SindriErrors.GatewayOff.With("harness.gateway.enabled isn't true in the profile (fix: set it; edits apply on save)");
        }

        if (await locator.Locate(request.Pwd, loaded.Profile.Repos ?? [], cancellationToken).ConfigureAwait(false) is not { } repo)
        {
            return SindriErrors.GatewayNoRepo.With("the directory isn't inside a repo of the profile (fix: run it from a checkout or worktree of a profiled repo)");
        }

        var grant = tokens.Mint(repo, Lifetime);
        return new MintGatewayTokenResponse(grant.Token, repo.Value, grant.ExpiresAt);
    }

    private async ValueTask<Result<Unit>> Audit(string target, string code, CancellationToken cancellationToken)
    {
        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var command = callers.Current is { } caller ? $"{caller.CommandId.Value}" : "none";
        var entry = events.Entry(EventTypes.GatewayTokenMinted, new GatewayTokenMinted(target, code), $"{EventTypes.GatewayTokenMinted}:{command}");
        var appended = await ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : Unit.Value;
    }
}
