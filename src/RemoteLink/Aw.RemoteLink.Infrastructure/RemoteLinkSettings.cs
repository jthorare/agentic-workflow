namespace Aw.RemoteLink.Infrastructure;

/// <summary>RemoteLink's infrastructure settings, read from the environment (SettingsFromEnvironment).</summary>
/// <param name="StateDirectory">Where RemoteLink keeps its state: $AW_STATE_DIR/remotelink, or ~/.agentic-workflow/remotelink.</param>
internal sealed record RemoteLinkSettings(string StateDirectory);
