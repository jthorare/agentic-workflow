namespace Aw.Sindri.Core.Reviews;

/// <summary>The two words a Reviews row's decision takes on the wire: what the reviewers' latest verdicts add up to.</summary>
public static class ReviewDecision
{
    /// <summary>At least one reviewer approved and none asks for changes.</summary>
    public const string Approved = "approved";

    /// <summary>At least one reviewer asks for changes.</summary>
    public const string Changes = "changes";
}
