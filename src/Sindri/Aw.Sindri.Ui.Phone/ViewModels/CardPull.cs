namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The pull request of a card, as its page sums it up.</summary>
/// <param name="Reference">'owner/name#42'.</param>
/// <param name="Title">Its title, or null when Sindri has no open record of it.</param>
/// <param name="Line">Its author, its size and where it stands.</param>
/// <param name="Repo">'owner/name'.</param>
/// <param name="Number">Its number.</param>
internal sealed record CardPull(string Reference, string? Title, string Line, string Repo, int Number)
{
    /// <summary>Gets a value indicating whether it is open, so that a merge can be asked for.</summary>
    public bool IsOpen { get; init; }

    /// <summary>Gets a value indicating whether Sindri counts it as ready to merge.</summary>
    public bool IsReady { get; init; }

    /// <summary>Gets what it is called by: its title, else its reference.</summary>
    public string Heading => Title ?? Reference;

    /// <summary>Reads 'owner/name#42'. It comes from other people's data, so any other form gives nothing.</summary>
    /// <param name="reference">The reference, or null.</param>
    /// <returns>The repo and the number, or null.</returns>
    internal static (string Repo, int Number)? Read(string? reference) =>
        reference?.Split('#') is [{ Length: > 2 } repo, var number]
        && repo.Split('/') is [{ Length: > 0 }, { Length: > 0 }]
        && int.TryParse(number, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) && n > 0
            ? (repo, n)
            : null;
}
