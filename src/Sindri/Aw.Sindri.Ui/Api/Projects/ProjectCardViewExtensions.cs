using Aw.Sindri.Contracts.Projects;
namespace Aw.Sindri.Ui.Api.Projects;

/// <summary>Client-side interpretation of ProjectCardView.</summary>
internal static class ProjectCardViewExtensions
{
    extension(ProjectCardView)
    {
        /// <summary>The prefix of a Linear-led project's id.</summary>
        internal static string LinearProjectPrefix => "linear:project/";

        /// <summary>Returns the Linear project id after <see cref="LinearProjectPrefix"/>, or null for non-led ids.</summary>
        internal static string? LinearProjectId(string id) =>
            id.StartsWith(ProjectCardView.LinearProjectPrefix, StringComparison.Ordinal) && id.Length > ProjectCardView.LinearProjectPrefix.Length
                ? id[ProjectCardView.LinearProjectPrefix.Length..]
                : null;
    }

}
