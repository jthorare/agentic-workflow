using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.StopSession;

/// <summary>A running agent that Sindri started.</summary>
/// <param name="Session">The agent as the collector saw it.</param>
/// <param name="Launch">Its launch.</param>
internal sealed record StoppableSession(ObservedSession Session, LaunchId Launch);
