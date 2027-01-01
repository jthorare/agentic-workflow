namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>The one box that holds a node's current launch ('LCH-…'): a follow-up or a continuation replaces it, and the node's cancel reads it.</summary>
/// <param name="launch">The first launch.</param>
internal sealed class LaunchBox(string launch)
{
    /// <summary>The current launch.</summary>
    public string Value { get; set; } = launch;
}
