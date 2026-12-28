namespace Aw.Sindri.Core.Forge;

/// <summary>Which forge repository a checkout was cloned from.</summary>
public interface IRepoOrigins
{
    /// <summary>The repository the checkout's 'origin' remote names.</summary>
    /// <param name="path">The checkout.</param>
    /// <returns>The repository, or null when there is no 'origin' or it names none.</returns>
    public PullRepo? Of(string path);
}
