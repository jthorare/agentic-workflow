using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Projects;

namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>The sheet's typed sources (#4499, <see cref="ProjectSheetViewModel"/> continued): chips and the two edit-form fields.</summary>
internal sealed partial class ProjectSheetViewModel
{
    /// <summary>The edit form's typed branches, one per line (#4499).</summary>
    public string EditBranches
    {
        get;
        set
        {
            Set(ref field, value);
            if (BranchesInvalid)
            {
                SaveError = string.Empty;
            }

            BranchesInvalid = false;
        }
    } = string.Empty;

    /// <summary>The edit form's typed item ids, one per line (#4499).</summary>
    public string EditItems
    {
        get;
        set
        {
            Set(ref field, value);
            if (ItemsInvalid)
            {
                SaveError = string.Empty;
            }

            ItemsInvalid = false;
        }
    } = string.Empty;

    /// <summary>Whether the last Save refused a line of the branches box.</summary>
    public bool BranchesInvalid { get; private set => Set(ref field, value); }

    /// <summary>Whether the last Save refused a line of the items box.</summary>
    public bool ItemsInvalid { get; private set => Set(ref field, value); }

    /// <summary>The typed branches and items as chips (#4499, #4569): one chip per branch (owner/name:branch, a trailing * for a prefix) and per item (its title with its id as tooltip, or the bare id).</summary>
    public IReadOnlyList<ProjectSourceChip> Sources { get; private set => Set(ref field, value); } = [];

#pragma warning disable CA1822, MA0041 // fixed words are properties because the view binds them
    /// <summary>The branches field's label.</summary>
    public string BranchesLabel => Labels.ProjectBranchesField;

    /// <summary>The items field's label.</summary>
    public string ItemsLabel => Labels.ProjectItemsField;

    /// <summary>The heading above the chips.</summary>
    public string SourcesHeading => Labels.ProjectSourcesHeading;
#pragma warning restore CA1822, MA0041

    // Resolves each typed item id through GET /sindri/items/{id} (#4569): a found item shows its title with its id as tooltip; a missing one stays the bare id.
    private async Task ResolveItemChips(Uri url, ProjectCardView card, int generation, CancellationToken cancellationToken)
    {
        if (card.Items is not { Count: > 0 } ids)
        {
            return;
        }

        string[] distinct = [.. ids.Distinct(StringComparer.Ordinal)];
        var answers = await Task.WhenAll(distinct.Select(id => Api.Item(url, id, cancellationToken))).ConfigureAwait(true);
        if (generation != _generation)
        {
            return;
        }

        var titles = ReadTitles(distinct, answers);
        if (titles.Count > 0)
        {
            Sources = ProjectSourceText.Chips(card.Branches, card.Items, titles);
        }
    }

    private static Dictionary<string, string> ReadTitles(string[] ids, Result<ItemView>[] answers)
    {
        var titles = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < ids.Length; i++)
        {
            if (answers[i].IsSuccess && UntrustedText.Line(answers[i].Value.Title).Trim() is { Length: > 0 } title)
            {
                titles[ids[i]] = title;
            }
        }

        return titles;
    }
}
