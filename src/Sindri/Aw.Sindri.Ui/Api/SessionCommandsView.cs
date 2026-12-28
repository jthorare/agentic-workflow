namespace Aw.Sindri.Ui.Api;

/// <summary>What GET /sindri/sessions/{provider}/{id}/commands answers: what a stop of the agent would end with it.</summary>
/// <param name="Commands">The first commands, one line each.</param>
/// <param name="More">How many more run.</param>
internal sealed record SessionCommandsView(IReadOnlyList<string> Commands, int More);
