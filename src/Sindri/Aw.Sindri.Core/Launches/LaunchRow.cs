using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Launches;

/// <summary>
/// A row of the 'launches' view (UI spec E-1, launcher L-10; keyed by launch id): one launch folded from 'item.open-requested' and the
/// launcher's outcome events. The row keeps the reported session id, so it survives 'sindri views rebuild'.
/// </summary>
/// <param name="Id">The launch.</param>
/// <param name="Item">The item.</param>
/// <param name="Repo">The item's repo, or null.</param>
/// <param name="Mode">Open, attach or resume.</param>
/// <param name="Target">The agent.</param>
/// <param name="ChosenBy">'click', 'default', or 'engine' for an unattended launch nobody asked for.</param>
/// <param name="State">Requested, started or failed.</param>
/// <param name="RequestedAt">When it was asked for (an engine launch: when it started).</param>
/// <param name="OutcomeAt">When the outcome was recorded, or null while requested.</param>
/// <param name="Code">The failure's catalogue code, otherwise null.</param>
/// <param name="Message">The failure's message with its fix, otherwise null.</param>
/// <param name="Stage">Where a failure stopped, or null.</param>
/// <param name="SessionId">The session id known at start, otherwise null.</param>
/// <param name="ReportedSessionId">The id 'session wrap' reported, otherwise null.</param>
/// <param name="TabTitle">The viewer's title, once started.</param>
/// <param name="Viewer">What the viewer did, once started (its detail is private to this view).</param>
/// <param name="Late">True when a client attached after 'launch.started' recorded 'unconfirmed'.</param>
/// <param name="Attach">The command that attaches to the session, once started.</param>
/// <param name="CatalogSource">Where the entry came from, once started.</param>
/// <param name="ArgvHash">The hash of the entry's argv template, once started.</param>
/// <param name="Ended">How the session ended, or null while it runs.</param>
/// <param name="Step">Which workflow instance, Step (state id) and attempt the launch belongs to; every member is null for an attended launch and for events recorded before the fields existed.</param>
/// <param name="Sequence">The ledger sequence that last changed the row.</param>
public sealed record LaunchRow(
    LaunchId Id,
    ItemId Item,
    RepoName? Repo,
    LaunchMode Mode,
    AgentId Target,
    string ChosenBy,
    LaunchState State,
    DateTimeOffset RequestedAt,
    DateTimeOffset? OutcomeAt,
    string? Code,
    string? Message,
    LaunchStage? Stage,
    SessionId? SessionId,
    SessionId? ReportedSessionId,
    string? TabTitle,
    LaunchViewer? Viewer,
    bool Late,
    IReadOnlyList<string>? Attach,
    CatalogSource? CatalogSource,
    string? ArgvHash,
    LaunchEnd? Ended,
    LaunchStep Step,
    long Sequence)
{
    /// <summary>The session id a resume uses: the one known at start, else the reported one.</summary>
    public SessionId? ResumableId => SessionId ?? ReportedSessionId;

    /// <summary>True when this row started an agent process: an attach row records the live session's id but starts nothing.</summary>
    public bool StartedProcess => State == LaunchState.Started && Mode != LaunchMode.Attach;

    /// <summary>True when a resume may address this row: it started a process, has ended, and has an id.</summary>
    public bool Resumable => StartedProcess && !Live && ResumableId is not null;

    /// <summary>True while the session exists: started and not ended.</summary>
    public bool Live => State == LaunchState.Started && Ended is null && Mode != LaunchMode.Attach;

    /// <summary>The failure's reason, read from the 'launch.failed' detail (SND-LAUNCH-012, or a sandbox code -014 to -021), otherwise null.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Reason { get; init; }

    /// <summary>The failure's credential source (SND-LAUNCH-017), read from the 'launch.failed' detail, otherwise null.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Source { get; init; }

    /// <summary>The model the launch asked for, read from 'launch.started' (#1008: the challenger's pick reads the drafter's); null when none was named and for launches recorded before the field.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Model { get; init; }

    /// <summary>The sandbox summary from 'launch.started' (sandbox spec §8); null when the launch was not sandboxed and for launches recorded before the field.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Sandbox.SandboxSummary? Sandbox { get; init; }

    /// <summary>The last turn end at which the skill session needed its owner (issue 4966); null when there was none, and for every launch but a skill's.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public LaunchOwnerWait? OwnerWait { get; init; }

    /// <summary>The folder the session works in, from 'launch.started'; null for a recipe's Step and for launches recorded before the field.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Folder { get; init; }

    /// <summary>The launch whose conversation a wake continued, from 'item.open-requested'; null for every other launch.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public LaunchId? Resumes { get; init; }

    /// <summary>The launch whose card stay a provider handover replaced, from 'item.open-requested'; null for every other launch.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public LaunchId? TakesOverFrom { get; init; }
}
