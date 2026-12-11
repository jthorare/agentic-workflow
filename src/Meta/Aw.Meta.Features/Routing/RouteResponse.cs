using Aw.Meta.Core.Routing;

namespace Aw.Meta.Features.Routing;

/// <summary>What routing found.</summary>
/// <param name="Suggestions">The switches suggested.</param>
/// <param name="Skipped">The lanes running out that cannot move, with the reason.</param>
/// <param name="Applied">Whether the suggestions were written to the team config.</param>
/// <param name="Warnings">Codex model names in the routing block that Codex does not list.</param>
/// <param name="Attention">Whether a suggestion or a model hint is waiting for the meta to act on it.</param>
/// <param name="ModelHints">The limited Claude lanes that can move to another Claude model in place with aw-meta lane-model; they are never applied by --apply.</param>
public sealed record RouteResponse(IReadOnlyList<RouteSuggestion> Suggestions, IReadOnlyList<RouteSkip> Skipped, bool Applied, bool Attention, IReadOnlyList<string>? Warnings = null, IReadOnlyList<RouteModelHint>? ModelHints = null);
