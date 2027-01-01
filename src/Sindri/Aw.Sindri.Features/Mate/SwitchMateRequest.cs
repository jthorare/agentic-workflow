using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Mate;

/// <summary>Lets another agent or model go on as the Mate (POST /sindri/mate/switch, issue 5696), at the end of the running answer.</summary>
/// <param name="Provider">'antigravity', 'claude-code' or 'codex'; null keeps the agent, or takes the next one when the model and the effort are null too.</param>
/// <param name="Model">A model of that agent; null takes the one it has, or the agent's usual one.</param>
/// <param name="Effort">How hard it thinks; null takes the default.</param>
internal sealed record SwitchMateRequest(string? Provider = null, string? Model = null, string? Effort = null) : ICommand<MateStatus>;
