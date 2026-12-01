namespace Aw.Sindri.Core.Profile;

/// <summary>The 'messages:' keys with their defaults (messages spec §8.5).</summary>
public static class MessagesProfile
{
    /// <summary>The request phrases when 'messages.requestPhrases' is absent (§7.2).</summary>
    public static IReadOnlyList<string> DefaultRequestPhrases { get; } = ["can you", "could you", "please", "need you", "when can"];

    /// <summary>The request phrases of a profile: its own list (an empty list means none), else the defaults.</summary>
    /// <param name="profile">The live profile, or null when none could be read.</param>
    /// <returns>The phrases.</returns>
    public static IReadOnlyList<string> RequestPhrases(SindriProfile? profile) =>
        throw new NotSupportedException("#3952: the reader is not built yet");
}
