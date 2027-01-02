using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>The steps whose effect rests on the owner having turned the workflow on: a merge, and a link that other steps take as proof or review.</summary>
public static class OwnerOnlySteps
{
    /// <summary>What a link to a review of a commit starts with.</summary>
    public const string ReviewedPrefix = "reviewed-sha:";

    private static readonly string[] _reserved = ["proof-passed:", ReviewedPrefix];

    /// <summary>Whether an evidence reference vouches for a commit.</summary>
    /// <param name="reference">The reference, with its values filled in.</param>
    /// <returns>True for a reserved start.</returns>
    public static bool IsReserved(string? reference) => ReservedStart(reference) is not null;

    /// <summary>The reserved start of an evidence reference.</summary>
    /// <param name="reference">The reference, with its values filled in.</param>
    /// <returns>The start, or null when the reference vouches for nothing.</returns>
    public static string? ReservedStart(string? reference) =>
        reference?.Trim() is { } text ? Array.Find(_reserved, p => text.StartsWith(p, StringComparison.OrdinalIgnoreCase)) : null;

    /// <summary>The step that makes this an owner's workflow, or null. A reference that is filled in later is checked when the link is made.</summary>
    /// <param name="spec">The revision's spec.</param>
    /// <returns>The step's id, or null.</returns>
    public static string? Find(GraphSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return spec.Nodes
            .FirstOrDefault(static n => string.Equals(n.Type, BoardCardMergeBlock.TypeName, StringComparison.Ordinal) || Vouches(n.Type, n.Config))
            ?.Id.Value;
    }

    /// <summary>Why this caller may not turn on such a workflow, or start a revision of it that isn't on; null when it may. The run itself is checked again when it merges or links.</summary>
    /// <param name="callers">Who asks.</param>
    /// <param name="spec">The revision's spec.</param>
    /// <param name="what">What the caller wants, for the refusal.</param>
    /// <returns>SND-AUTH-002 with the step's id, or null.</returns>
    public static Error? Refusal(ICallerContextAccessor callers, GraphSpec spec, string what) =>
        Find(spec) is { } step ? OwnerCaller.RefusalUnlessOwner(callers, $"{what} a workflow whose step '{step}' merges or vouches for a commit") : null;

    private static bool Vouches(string type, JsonObject config) =>
        (string.Equals(type, BoardCardLinkBlock.TypeName, StringComparison.Ordinal) && IsReserved(ConfigValues.Text(config["reference"])))
        || (string.Equals(type, BoardCardUpsertBlock.TypeName, StringComparison.Ordinal) && IsReserved(ConfigValues.Text(config["evidence"])));
}
