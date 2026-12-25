namespace Aw.Sindri.Ui.Api.Sessions;

/// <summary>Body of POST /sindri/sessions/{provider}/{id}/focus.</summary>
internal sealed record SessionFocusBody(DateTimeOffset? ExpectStartedAt = null);
