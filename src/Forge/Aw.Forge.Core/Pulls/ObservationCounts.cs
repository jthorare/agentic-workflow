namespace Aw.Forge.Core.Pulls;

/// <summary>How much each source of a reading gave.</summary>
/// <param name="Requests">Requests sent for the reading.</param>
/// <param name="Threads">Review threads read.</param>
/// <param name="ThreadTotal">The thread total the forge reported, or null when it reported none.</param>
/// <param name="InlineComments">Inline comments read, replies included.</param>
/// <param name="Reviews">Reviews read.</param>
/// <param name="Comments">Conversation comments read.</param>
/// <param name="Checks">Check runs and statuses read.</param>
public sealed record ObservationCounts(int Requests, int Threads, int? ThreadTotal, int InlineComments, int Reviews, int Comments, int Checks);
