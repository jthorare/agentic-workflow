using System.Globalization;
using Aw.Sindri.Contracts.Projects;

namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>One open PR row in a project's sheet (#2971), kept by repo and number across refreshes so focus stays.</summary>
internal sealed class ProjectSheetPrItem : ObservableObject
{
    internal ProjectSheetPrItem(ProjectTruthPrView pr)
    {
        (Repo, Number) = (pr.Repo, pr.Number);
        Ref = string.Create(CultureInfo.InvariantCulture, $"{pr.Repo}#{pr.Number}");
        Update(pr);
    }

    /// <summary>owner/name.</summary>
    public string Repo { get; }

    /// <summary>The pull request number.</summary>
    public int Number { get; }

    /// <summary>"acme/api#1".</summary>
    public string Ref { get; }

    /// <summary>"acme/api#1 · Fix checkout".</summary>
    public string Text { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Updates the row in place from a newer serving of the same PR.</summary>
    internal void Update(ProjectTruthPrView pr) => Text = Ref + " · " + UntrustedText.Line(pr.Title);
}
