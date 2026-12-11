using System.Text.Json.Serialization;

namespace Aw.Meta.Features.LaneModel;

/// <summary>What a model switch did, or with a dry run what it would do.</summary>
/// <param name="Lane">The lane.</param>
/// <param name="Model">The model the lane was moved to.</param>
/// <param name="DryRun">Whether nothing was sent.</param>
/// <param name="Steps">The steps, in order.</param>
/// <param name="MenuDismissed">Whether the usage-limit menu was open and Escape closed it.</param>
/// <param name="Confirmation">The line Claude Code printed to confirm the switch; null for a dry run.</param>
/// <param name="Resumed">Whether the resume line was typed.</param>
/// <param name="Warning">What the switch did not verify or write but went on past; null when nothing is in doubt.</param>
public sealed record LaneModelResponse(string Lane, string Model, bool DryRun, IReadOnlyList<string> Steps, bool MenuDismissed, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Confirmation, bool Resumed, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Warning = null);
