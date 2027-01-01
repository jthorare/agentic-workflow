using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Setup;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>
/// Toggles on-call Linear auto-triage in the live profile (POST /sindri/linear/triage/on-call, #5249): for a person or an agent session (SND-AUTH-002 otherwise).
/// Validates the triage store and records the initial backlog baseline before saving profile.yaml so a damaged or unwritable store never leaves
/// <c language="text">boards.triage.enabled: true</c> on disk; disabling preserves all cards, decisions and history.
/// </summary>
internal sealed class SetLinearTriageOnCallService(
    ICallerContextAccessor callers,
    IProfileKeyWriter writer,
    IProfileTextParser parser,
    ILinearTriageStore store,
    ILinearIssueFacts facts,
    TimeProvider clock) : IService<SetLinearTriageOnCallRequest, SetLinearTriageOnCallResponse>
{
    private const string EnabledKey = "boards.triage.enabled";

    public async ValueTask<Result<SetLinearTriageOnCallResponse>> Handle(SetLinearTriageOnCallRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.RefusalUnlessPaired(callers, "Changing on-call auto-triage") is { } refused)
        {
            return refused;
        }

        var plan = writer.Plan(EnabledKey, request.Enabled ? "true" : "false");
        if (plan.IsError)
        {
            return plan.Error;
        }

        var loaded = parser.Parse(plan.Value.Text, plan.Value.Path);
        if (loaded.IsError)
        {
            return loaded.Error;
        }

        var baseline = await PrepareBaseline(request.Enabled, cancellationToken).ConfigureAwait(false);
        if (baseline.IsError)
        {
            return baseline.Error;
        }

        var saved = writer.Save(plan.Value);
        if (saved.IsError)
        {
            return saved.Error;
        }

        var source = await facts.Source(cancellationToken).ConfigureAwait(false);
        var viewer = source.IsSuccess ? source.Value.Viewer : null;
        return new SetLinearTriageOnCallResponse(GetLinearTriageService.BuildOnCall(loaded.Value.Profile, viewer, baseline.Value.BaselineAt), plan.Value.Changed, baseline.Value.Baselined);
    }

    private async ValueTask<Result<(DateTimeOffset? BaselineAt, bool Baselined)>> PrepareBaseline(bool enabled, CancellationToken cancellationToken)
    {
        var snapshot = await store.Read(cancellationToken).ConfigureAwait(false);
        if (snapshot.IsError)
        {
            return snapshot.Error;
        }

        if (!enabled || snapshot.Value.OnCallBaselineAt is not null)
        {
            return (snapshot.Value.OnCallBaselineAt, false);
        }

        var now = clock.GetUtcNow();
        var marked = await store.MarkOnCallBaseline(now, cancellationToken).ConfigureAwait(false);
        return marked.IsError ? marked.Error : (now, true);
    }
}
