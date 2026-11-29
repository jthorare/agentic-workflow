namespace Aw.Meta.Core.Events;

/// <summary>One override the retry guard recorded: the agent repeated a denied call on purpose, with a reason.</summary>
/// <param name="Hash">The call hash that was let through.</param>
/// <param name="Kind">The kind of its problem.</param>
/// <param name="Reason">The reason the agent gave (at most 120 characters).</param>
/// <param name="At">When the guard recorded it (UTC, as the file has it).</param>
public sealed record OverrideFacts(string Hash, string Kind, string Reason, string At);
