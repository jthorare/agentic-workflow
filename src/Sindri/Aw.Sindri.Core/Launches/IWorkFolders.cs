namespace Aw.Sindri.Core.Launches;

/// <summary>Compares folders on this computer. A repo's path in the profile can go through a link, and an agent records where the link leads.</summary>
public interface IWorkFolders
{
    /// <summary>True when both paths lead to one folder, also when it is gone.</summary>
    /// <param name="left">A path.</param>
    /// <param name="right">Another path.</param>
    /// <returns>False too for a path that is not a full one.</returns>
    public bool Same(string left, string right);
}
