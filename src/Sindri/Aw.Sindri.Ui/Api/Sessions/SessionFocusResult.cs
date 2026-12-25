namespace Aw.Sindri.Ui.Api.Sessions;

/// <summary>Response of POST /sindri/sessions/{provider}/{id}/focus.</summary>
internal sealed record SessionFocusResult(string Outcome, string Method, string Text, IReadOnlyList<string>? Copy = null);
