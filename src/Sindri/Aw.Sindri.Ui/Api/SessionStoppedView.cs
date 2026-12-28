namespace Aw.Sindri.Ui.Api;

/// <summary>What POST /sindri/sessions/{provider}/{id}/stop answers.</summary>
/// <param name="Outcome">"ended", or "gone" for an agent that had ended already.</param>
internal sealed record SessionStoppedView(string Outcome);
