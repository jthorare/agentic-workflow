namespace Aw.Forge.Core.Pulls;

/// <summary>What kind of account the forge says wrote something.</summary>
public enum ActorKind
{
    /// <summary>A person's account.</summary>
    User = 1,

    /// <summary>A bot account (GitHub: user.type Bot).</summary>
    Bot = 2,

    /// <summary>No attribution: a deleted account or a missing user.</summary>
    Missing = 3,
}
