namespace Aw.Sindri.Features.GetLastStart;

/// <summary>What the last 2xx one-off start used.</summary>
/// <param name="Repo">The repo name, or null when no start was recorded (or the file can't be read).</param>
/// <param name="Agent">The agent id, or null likewise.</param>
/// <param name="Repos">The repos of the profile, in its order; empty when the profile can't be read.</param>
/// <param name="Agents">The agents this computer may use, each with whether it is ready; the one a start without a named agent takes stands first.</param>
public sealed record LastStartView(string? Repo, string? Agent, IReadOnlyList<LastStartRepo> Repos, IReadOnlyList<LastStartAgent> Agents);
