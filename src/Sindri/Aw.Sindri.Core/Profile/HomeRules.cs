using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.Home;

namespace Aw.Sindri.Core.Profile;

/// <summary>The checks of 'home.rank.weights': each key is a row reason, each value a whole number from 0 to 9.</summary>
internal static class HomeRules
{
    /// <summary>The highest weight a profile can give a reason.</summary>
    internal const int MaxWeight = 9;

    /// <summary>Checks the profile's 'home' block.</summary>
    /// <param name="home">The block, or null.</param>
    /// <returns>SND-PROFILE-002 naming the key path and the fix, or null.</returns>
    internal static Error? Check(HomeSettings? home)
    {
        foreach (var (reason, weight) in (home?.Rank?.Weights ?? new Dictionary<string, int>(StringComparer.Ordinal)).OrderBy(static p => p.Key, StringComparer.Ordinal))
        {
            var path = "home.rank.weights." + reason;
            if (!HomeKindNames.TryParse(reason, out _))
            {
                return Invalid(path, $"is not a Home row reason (fix: use one of {string.Join(", ", HomeKindNames.All)})");
            }

            if (weight is < 0 or > MaxWeight)
            {
                return Invalid(path, string.Create(CultureInfo.InvariantCulture, $"is {weight} (fix: use a whole number from 0 to {MaxWeight})"));
            }
        }

        return null;
    }

    private static Error Invalid(string keyPath, string problem) => SindriErrors.ProfileInvalid.With($"{keyPath}: {problem}");
}
