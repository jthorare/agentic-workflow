namespace Aw.Meta.Core.Routing;

/// <summary>A limited Claude lane that could move to another Claude model in place (aw-meta lane-model), when routing.models.claude-code lists one.</summary>
/// <param name="Lane">The lane name.</param>
/// <param name="FromModel">Its model now; null when the config does not say.</param>
/// <param name="ToModel">The other listed model.</param>
/// <param name="Reason">Why the lane is limited.</param>
public sealed record RouteModelHint(string Lane, string? FromModel, string ToModel, string Reason)
{
    /// <summary>The line the CLI prints.</summary>
    /// <returns>switch lane from claude-code/m to claude-code/n because reason; run: aw-meta lane-model lane --model n.</returns>
    public override string ToString() =>
        $"switch {Lane}{(FromModel is { } from ? $" from claude-code/{from}" : string.Empty)} to claude-code/{ToModel} because {Reason}; run: aw-meta lane-model {Lane} --model {ToModel}";
}
