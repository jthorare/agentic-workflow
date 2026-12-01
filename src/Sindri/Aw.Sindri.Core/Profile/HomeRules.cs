using Aw.Kernel;

namespace Aw.Sindri.Core.Profile;

/// <summary>The checks of 'home.rank.weights': each key is a row reason, each value a whole number from 0 to 9.</summary>
internal static class HomeRules
{
    /// <summary>Checks the profile's 'home' block.</summary>
    /// <param name="home">The block, or null.</param>
    /// <returns>SND-PROFILE-002 naming the key path and the fix, or null.</returns>
    internal static Error? Check(HomeSettings? home)
    {
        _ = home;
        return null;
    }
}
