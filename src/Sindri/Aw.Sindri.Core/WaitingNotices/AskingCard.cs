using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Core.WaitingNotices;

/// <summary>A card whose own agent asks at a permission or input prompt.</summary>
/// <param name="Card">The card.</param>
/// <param name="Since">When the agent began to ask.</param>
public sealed record AskingCard(WaitingCard Card, DateTimeOffset Since)
{
    /// <summary>Why it asks; null when no source says.</summary>
    public AskingReason? Reason { get; init; }

    /// <summary>The tool an approval is for.</summary>
    public string? Tool { get; init; }

    /// <summary>The Sindri launch of the asking session.</summary>
    public LaunchId? Launch { get; init; }

    /// <summary>The asking session as the session list names it ('&lt;provider&gt;/&lt;id&gt;'), or null.</summary>
    public string? Session { get; init; }

    /// <summary>The profile repo the asking session works in.</summary>
    public RepoName? Repo { get; init; }
}
