namespace Aw.Sindri.Core.Setup;

/// <summary>Whether a repo's folder can be used (#6964).</summary>
public enum FolderReach
{
    /// <summary>The folder is there and can be read.</summary>
    Present,

    /// <summary>No folder is at the path.</summary>
    Gone,

    /// <summary>The folder may be there, and Sindri may not read it.</summary>
    Unreadable,
}
