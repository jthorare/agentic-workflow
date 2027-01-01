namespace Aw.Sindri.Ui.Phone.Projects;

/// <summary>The order of the projects in a group.</summary>
internal enum PhoneProjectSort
{
    /// <summary>The newest activity first.</summary>
    Updated,

    /// <summary>The soonest target first.</summary>
    Target,

    /// <summary>A to Z.</summary>
    Name,

    /// <summary>The most work done first; a project with no work item goes last.</summary>
    Progress,
}
