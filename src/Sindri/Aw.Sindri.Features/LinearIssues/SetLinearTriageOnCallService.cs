using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Setup;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>
/// Toggles on-call Linear auto-triage in the live profile (POST /sindri/linear/triage/on-call, #5249): owner only (SND-AUTH-002 for sessions).
/// First enable records the backlog baseline timestamp so existing tickets never storm; disabling preserves all cards, decisions and history.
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
        if (OwnerCaller.Refusal(callers, "Changing on-call auto-triage") is { } refused)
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

        var saved = writer.Save(plan.Value);
        if (saved.IsError)
        {
            return saved.Error;
        }

        return await Finalize(request.Enabled, plan.Value.Changed, loaded.Value.Profile, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<SetLinearTriageOnCallResponse>> Finalize(bool enabled, bool changed, SindriProfile profile, CancellationToken cancellationToken)
    {
        var snapshot = await store.Read(cancellationToken).ConfigureAwait(false);
        if (snapshot.IsError)
        {
            return snapshot.Error;
        }

        var baselineAt = snapshot.Value.OnCallBaselineAt;
        var baselined = false;
        if (enabled && baselineAt is null)
        {
            var now = clock.GetUtcNow();
            var marked = await store.MarkOnCallBaseline(now, cancellationToken).ConfigureAwait(false);
            if (marked.IsError)
            {
                return marked.Error;
            }

            baselineAt = now;
            baselined = true;
        }

        var source = await facts.Source(cancellationToken).ConfigureAwait(false);
        var viewer = source.IsSuccess ? source.Value.Viewer : null;
        return new SetLinearTriageOnCallResponse(GetLinearTriageService.BuildOnCall(profile, viewer, baselineAt), changed, baselined);
    }
}
