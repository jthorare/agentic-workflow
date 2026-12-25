using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.ReviveSession;

/// <summary>'POST /sindri/launches/{launchId}/revive' (issue 6385): a person brings a lost agent that reports again back to live.</summary>
/// <param name="Launch">The launch.</param>
public sealed record ReviveSessionRequest(LaunchId Launch) : ICommand<CommandAccepted>;
