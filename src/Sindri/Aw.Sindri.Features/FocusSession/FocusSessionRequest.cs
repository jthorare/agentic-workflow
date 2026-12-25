using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.FocusSession;

/// <summary>POST /sindri/sessions/{provider}/{id}/focus (collector spec CA-4, CO-4a; #3023).</summary>
internal sealed record FocusSessionRequest(SessionRef Ref, DateTimeOffset? ExpectStartedAt = null) : ICommand<SessionFocusOutcome>;
