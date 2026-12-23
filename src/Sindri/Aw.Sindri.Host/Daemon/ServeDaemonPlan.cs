namespace Aw.Sindri.Host.Daemon;

/// <summary>What 'sindri serve install-daemon' writes and runs.</summary>
/// <param name="Path">Where the plist goes.</param>
/// <param name="Plist">The plist's text.</param>
/// <param name="Commands">The launchctl commands, in order, with the user id left as '&lt;uid&gt;'.</param>
internal sealed record ServeDaemonPlan(string Path, string Plist, IReadOnlyList<string> Commands);
