using Aw.Hooks.Core.Ids;

namespace Aw.Hooks.Core.Model;

/// <summary>Parameters for evaluating whether an advisory hook should be skipped due to session budget.</summary>
/// <param name="Hook">Hook name (optional leading 'aw:' prefix stripped).</param>
/// <param name="EventName">Hook event name.</param>
/// <param name="SessionId">Validated session ID, or null (calls without a valid session ID are never skipped).</param>
/// <param name="Provider">Host provider.</param>
/// <param name="CallTag">Optional call correlation tag.</param>
public sealed record HookBudgetCheck(
    string Hook,
    string? EventName,
    SafeId? SessionId,
    ProviderKind Provider,
    string? CallTag);
