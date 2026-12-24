using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Features.Boards;

/// <summary>Who allowed a merge.</summary>
/// <param name="How">'press', 'drag' (both the owner's own) or 'permission'.</param>
/// <param name="Actor">The owner, or who gave the permission.</param>
/// <param name="At">When the press or drag happened, or the permission was given.</param>
public sealed record MergeAllowedBy(MergeAllowance How, string Actor, DateTimeOffset At);
