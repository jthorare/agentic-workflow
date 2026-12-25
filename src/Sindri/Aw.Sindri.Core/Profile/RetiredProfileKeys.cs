namespace Aw.Sindri.Core.Profile;

/// <summary>
/// The profile keys that Sindri still accepts and no longer reads, so that an old profile loads. 'sandbox.limits.sessions' counted the agents that ran at once;
/// by the owner's decision (2026-12-23) nothing counts agents, and only low memory or a nearly full disk makes a new start wait.
/// </summary>
public static class RetiredProfileKeys
{
    /// <summary>The check's name in the doctor.</summary>
    public const string Name = "profile:retired";

    /// <summary>What the doctor's fix says.</summary>
    public const string Fix = "remove the key from the profile";

    /// <summary>The line for <paramref name="profile"/>, as 'sindri profile validate' and the doctor say it.</summary>
    /// <param name="profile">The profile as loaded.</param>
    /// <returns>One line, or null when the profile holds no retired key.</returns>
    public static string? For(SindriProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return profile.Sandbox?.Limits?.Sessions is null
            ? null
            : "sandbox.limits.sessions does nothing: Sindri no longer counts agents, and a new start waits only for memory or disk (fix: remove the key)";
    }
}
