namespace Aw.Sindri.Contracts.Boards;

/// <summary>How often a card was checked.</summary>
/// <param name="Times">How often the check was started.</param>
/// <param name="Others">How often the verdict was another one than the newest.</param>
/// <param name="OthersHere">How many of those were on the newest proof's two commits.</param>
/// <param name="WithoutVerdict">How many starts have no verdict.</param>
public sealed record ProofTallyView(int Times, int Others, int OthersHere, int WithoutVerdict);
