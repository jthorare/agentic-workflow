using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

/// <summary>What a person was shown before a switch ends a background command (issue 5696).</summary>
/// <param name="Agent">The chosen agent.</param>
/// <param name="Model">The chosen model.</param>
/// <param name="Effort">The chosen effort.</param>
/// <param name="Old">The launch the switch ends.</param>
/// <param name="Since">Since when the command runs; another time is another command.</param>
internal sealed record CardSwitchWarning(string? Agent, string? Model, string? Effort, LaunchId Old, DateTimeOffset? Since);
