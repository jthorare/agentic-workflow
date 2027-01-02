using Aw.Sindri.Contracts.Sessions;

namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>A start of an agent that was sent and is not settled, and when.</summary>
/// <param name="Request">What was sent.</param>
/// <param name="At">When it was first sent.</param>
internal sealed record SentStart(StartAgentRequest Request, DateTimeOffset At);
