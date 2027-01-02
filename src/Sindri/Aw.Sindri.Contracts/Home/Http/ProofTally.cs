namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>How often a card was checked before the verdict it shows. It counts over every check and commit the card ever had.</summary>
/// <param name="Times">How often the check was started.</param>
/// <param name="Others">How often the verdict was another one than the newest.</param>
/// <param name="OthersHere">How many of those were on the newest proof's two commits.</param>
/// <param name="WithoutVerdict">How many starts have no verdict: stopped, failed or still running.</param>
public sealed record ProofTally(int Times, int Others, int OthersHere, int WithoutVerdict);
