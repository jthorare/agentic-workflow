namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>A board a new card can go on.</summary>
/// <param name="Id">Its id.</param>
/// <param name="Name">Its name.</param>
/// <param name="Repo">Its repository ('owner/name'), or null.</param>
internal sealed record FaultBoard(string Id, string Name, string? Repo)
{
    /// <summary>The name, which a list draws and a screen reader says.</summary>
    /// <returns><see cref="Name"/>.</returns>
    public override string ToString() => Name;
}
