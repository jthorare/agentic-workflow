using System.Text.Json;
using Aw.Forge.Core.Pulls;

namespace Aw.Forge.Infrastructure.GitHub;

/// <summary>
/// The required-check policy of the base branch: branch protection (from the branch answer, readable without admin) and the
/// rulesets that apply to the branch. A source that could not be read makes the policy unknown, never empty.
/// </summary>
internal sealed partial class GitHubObservation
{
    private async ValueTask<RequiredChecks> Required(string baseRef, JsonElement branch, CancellationToken cancellationToken)
    {
        var contexts = new List<RequiredContext>();
        var known = Protection(branch, contexts);
        var gapsBefore = _gaps.Count;
        var rules = await List("policy", BranchRulesPath(baseRef), arrayProperty: null, cancellationToken).ConfigureAwait(false);
        if (_gaps.Count > gapsBefore)
        {
            known = false;
            Add(ObservationGapKind.PolicyUnknown, "policy", "the branch rulesets could not be read completely");
        }

        contexts.AddRange(rules
            .Where(r => r.Str("type") == "required_status_checks")
            .SelectMany(r => (r.At("parameters")?.At("required_status_checks") ?? default).Items())
            .Select(c => new RequiredContext(c.Str("context"), AppOf(c, "integration_id"), "ruleset")));
        return new RequiredChecks(known, contexts);
    }

    private string BranchRulesPath(string branch) =>
        _repoPath + "/rules/branches/" + string.Join('/', branch.Split('/').Select(Uri.EscapeDataString)) + "?per_page=100";

    // Adds protection's required contexts; false when protection could not be read.
    private bool Protection(JsonElement branch, List<RequiredContext> contexts)
    {
        if (branch.ValueKind != JsonValueKind.Object)
        {
            Add(ObservationGapKind.PolicyUnknown, "policy", "the base branch could not be read, so its protection is unknown");
            return false;
        }

        if (!branch.Flag("protected"))
        {
            return true;
        }

        if (branch.At("protection") is not { } protection)
        {
            Add(ObservationGapKind.PolicyUnknown, "policy", "the branch is protected but its protection was not readable");
            return false;
        }

        if (protection.At("required_status_checks") is { } checks)
        {
            contexts.AddRange(ProtectionContexts(checks));
        }

        return true;
    }

    private static IEnumerable<RequiredContext> ProtectionContexts(JsonElement checks)
    {
        var listed = (checks.At("checks") ?? default).Items().ToList();
        if (listed.Count > 0)
        {
            return listed.Select(c => new RequiredContext(c.Str("context"), AppOf(c, "app_id"), "protection"));
        }

        // why: older answers list bare context names only; any source may then report them
        return (checks.At("contexts") ?? default).Items()
            .Where(c => c.ValueKind == JsonValueKind.String)
            .Select(c => new RequiredContext(c.GetString() ?? string.Empty, AppId: null, "protection"));
    }

    // why: GitHub sends null or -1 for "any source"; only a positive id binds a context to one App
    private static long? AppOf(JsonElement json, string name) => json.Long(name) is > 0 and var id ? id : null;
}
