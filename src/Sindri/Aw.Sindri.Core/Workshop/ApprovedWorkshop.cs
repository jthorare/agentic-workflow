using Aw.Kernel;

namespace Aw.Sindri.Core.Workshop;

/// <summary>Steps that a person approved for this repo. A run starts only from one of these, and it can't be made without the approval of exactly its steps.</summary>
public sealed class ApprovedWorkshop
{
    private ApprovedWorkshop(WorkshopTarget target, WorkshopPlan plan)
    {
        Target = target;
        Plan = plan;
    }

    /// <summary>Gets the checkout.</summary>
    public WorkshopTarget Target { get; }

    /// <summary>Gets the steps.</summary>
    public WorkshopPlan Plan { get; }

    /// <summary>Joins the steps with their approval.</summary>
    /// <param name="target">The checkout.</param>
    /// <param name="plan">The steps that shall run.</param>
    /// <param name="approval">What a person approved, or null.</param>
    /// <returns>The approved steps, or SND-WORKSHOP-005 when the approval is missing or is for another repo, folder or list of steps.</returns>
    public static Result<ApprovedWorkshop> Of(WorkshopTarget target, WorkshopPlan plan, WorkshopApproval? approval)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(plan);
        return approval is not null && Same(approval.Repo, target.Repo) && Same(approval.Root, target.Root) && Same(approval.Hash, plan.Hash)
            ? new ApprovedWorkshop(target, plan)
            : SindriErrors.WorkshopNotApproved.With($"no person approved these steps yet (fix: read them with sindri workshop show, then sindri workshop approve {plan.Hash})");
    }

    private static bool Same(string one, string other) => string.Equals(one, other, StringComparison.Ordinal);
}
