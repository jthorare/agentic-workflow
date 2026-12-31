using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Contracts.Workflows;

namespace Aw.Sindri.Ui.Api.Workflows;

/// <summary>Which workflow reviews pull requests: 'pr-review', or a numbered one ('pr-review-2') after the person deleted it, since a deleted workflow keeps its name.</summary>
internal static class ReviewWorkflow
{
    /// <summary>The template it is made from, and its first name.</summary>
    internal const string Template = "pr-review";

    private const int MostNames = 9;

    /// <summary>Asks for the names in order, up to the first that isn't deleted.</summary>
    /// <param name="read">Reads the workflow of a name.</param>
    /// <returns>The name to use, null when every one is deleted; and the last answer.</returns>
    internal static async Task<(string? Slug, Result<WorkflowView> Workflow)> Find(Func<string, Task<Result<WorkflowView>>> read)
    {
        for (var n = 1; ; n++)
        {
            var slug = n == 1 ? Template : $"{Template}-{n.ToString(CultureInfo.InvariantCulture)}";
            var workflow = await read(slug).ConfigureAwait(true);
            if (workflow.IsError || workflow.Value.ArchivedAt is null)
            {
                return (slug, workflow);
            }

            if (n == MostNames)
            {
                return (null, workflow);
            }
        }
    }
}
