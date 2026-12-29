
namespace Aw.Sindri.Core.Launch;

/// <summary>The one rule for a launch's session name in its host: 'snd-&lt;launch id&gt;' (API P10a addendum, 2026-10-16). The launcher names the session with it and the launcher service addresses it with it.</summary>
public static class LaunchSessionName
{
    /// <summary>The name of <paramref name="launch"/>'s session.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>The name.</returns>
    public static string For(LaunchId launch) => "snd-" + launch.Value;

    /// <summary>The provider-qualified session reference for <paramref name="launch"/>: '&lt;provider&gt;/snd-&lt;launch id&gt;'.</summary>
    /// <param name="provider">The agent provider id (e.g. 'claude-code', 'antigravity', 'codex').</param>
    /// <param name="launch">The launch.</param>
    /// <returns>The session reference.</returns>
    public static string Ref(string provider, LaunchId launch) => $"{provider}/{For(launch)}";

    /// <summary>The provider-qualified session reference for <paramref name="launch"/>: '&lt;provider&gt;/snd-&lt;launch id&gt;'.</summary>
    /// <param name="provider">The agent provider.</param>
    /// <param name="launch">The launch.</param>
    /// <returns>The session reference.</returns>
    public static string Ref(AgentId provider, LaunchId launch) => Ref(provider.Value, launch);
}
