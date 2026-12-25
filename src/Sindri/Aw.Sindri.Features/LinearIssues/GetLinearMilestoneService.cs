using Aw.Context.Core;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Missions;

namespace Aw.Sindri.Features.LinearIssues;

internal sealed class GetLinearMilestoneService(ICallerContextAccessor callers, LinearScopes scopes, ILinearMilestoneReads? reads = null) : IService<GetLinearMilestoneRequest, LinearMilestoneResponse>
{
    public async ValueTask<Result<LinearMilestoneResponse>> Handle(GetLinearMilestoneRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.Refusal(callers, "Reading a Linear milestone") is { } refused)
        {
            return refused;
        }
        if (!MissionMilestoneRules.TryParseKey(request.Milestone, out var raw) || !ExternalId.TryFrom(raw, out var id))
        {
            return SindriErrors.InvalidInput.With("the milestone is its Linear id or linear:milestone/<id>");
        }
        var scope = await scopes.Write(cancellationToken).ConfigureAwait(false);
        Result<ContextSettings> settings = scope.IsError ? scope.Error : SettingsReader.Read(scope.Value.Settings);
        return settings.IsError ? settings.Error
            : settings.Value.Linear is not { } linear ? ContextErrors.SourceNotConfigured.With("context.sources.linear is not configured.")
            : reads is null ? ContextErrors.SourceNotConfigured.With("Linear milestone reads are not wired.")
            : Map(id, await reads.Milestone(linear, id, cancellationToken).ConfigureAwait(false));
    }

    private static Result<LinearMilestoneResponse> Map(ExternalId id, Result<LinearMilestoneView?> read) =>
        read.IsError ? string.Equals(read.Error.Code, ContextErrors.SourceUnavailable.Code, StringComparison.Ordinal) ? LinearHubErrors.Unreachable.With(read.Error.Message) : read.Error
        : read.Value is { } m ? new LinearMilestoneResponse(new MissionMilestone(MissionMilestoneRules.KeyPrefix + m.Id.Value, m.Name, m.ProjectName, m.ProjectUrl, m.TargetDate), [.. m.Issues.Select(static i => new MissionStageIssue(i.Key.ToString(), i.Title, i.StateName, i.StateType))], m.HasMoreIssues)
        : LinearHubErrors.IssueNotFound.With($"No Linear milestone {id.Value} in your teams.");
}
