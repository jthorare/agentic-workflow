namespace Aw.Sindri.Core.Home;

/// <summary>
/// The input checks every <see cref="IMetaTeamReader"/> runs before it opens a file or runs a program (D12, R5-07): a team name is aw-meta's own
/// (TeamLayout.IsValidName: lowercase ASCII letters, digits and '-', not starting with '-', here also at most 64 characters), so it can't climb out of
/// $AW_STATE_DIR/meta/teams or pass as a program option; a pull request number is above 0.
/// </summary>
public static class MetaQueryRules
{
    /// <summary>The longest team name a reader accepts.</summary>
    public const int MaxTeamLength = 64;

    /// <summary>What is wrong with a team name, or null when it is valid. Null itself is valid: the legacy flat layout.</summary>
    /// <param name="team">The team name.</param>
    /// <returns>The problem, or null.</returns>
    public static string? TeamProblem(string? team) =>
        team is null ? null
        : team.Length is 0 or > MaxTeamLength || !(char.IsAsciiDigit(team[0]) || char.IsAsciiLetterLower(team[0])) || !team.All(static c => char.IsAsciiDigit(c) || char.IsAsciiLetterLower(c) || c == '-')
            ? "the team name must be 1 to 64 lowercase letters, digits or '-', starting with a letter or digit"
            : null;

    /// <summary>What is wrong with a pull request number, or null when it is valid.</summary>
    /// <param name="pr">The pull request number.</param>
    /// <returns>The problem, or null.</returns>
    public static string? PrProblem(int pr) => pr > 0 ? null : "the pull request number must be above 0";
}
