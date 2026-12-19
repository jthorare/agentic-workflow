namespace Aw.RemoteLink.Core;

/// <summary>The answer to <c>GET /app/ready</c>.</summary>
/// <param name="Kind">What answered.</param>
/// <param name="Install">The install id it named, for <see cref="ReachKind.Sindri"/>.</param>
public sealed record ReachedAnswer(ReachKind Kind, InstallId? Install = null)
{
    /// <summary>Gets the answer of a port where nothing answers.</summary>
    public static ReachedAnswer NoAnswer { get; } = new(ReachKind.NoAnswer);

    /// <summary>Gets the answer of a port where something else answers.</summary>
    public static ReachedAnswer NotSindri { get; } = new(ReachKind.NotSindri);
}
