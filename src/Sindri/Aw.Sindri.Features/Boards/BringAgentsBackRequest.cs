using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>Brings back the agents that ended together and were at work (POST /sindri/agents/bring-back, issue 7063). Only a person may ask.</summary>
/// <param name="At">The group, by the time the read gave.</param>
public sealed record BringAgentsBackRequest(DateTimeOffset At) : ICommand<BringAgentsBackResponse>;
