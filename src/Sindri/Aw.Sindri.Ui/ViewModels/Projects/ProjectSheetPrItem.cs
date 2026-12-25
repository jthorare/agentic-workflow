using System.Globalization;
using Aw.Sindri.Ui.Api.Projects;

namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>One open PR row in a project's sheet (#2971).</summary>
internal sealed class ProjectSheetPrItem
{
    internal ProjectSheetPrItem(ProjectTruthPrView pr)
    {
        (Repo, Number, State, Url) = (pr.Repo, pr.Number, pr.State, pr.Url);
        Title = UntrustedText.Line(pr.Title);
        Ref = string.Create(CultureInfo.InvariantCulture, $"{pr.Repo}#{pr.Number}");
        Text = string.Create(CultureInfo.InvariantCulture, $"{Ref} · {Title}");
    }

    /// <summary>owner/name.</summary>
    public string Repo { get; }

    /// <summary>The pull request number.</summary>
    public int Number { get; }

    /// <summary>The served state word ("ciRed", "waiting", "unknown", "ready", "draft").</summary>
    public string State { get; }

    /// <summary>The pull request's URL on the forge.</summary>
    public string Url { get; }

    /// <summary>The title, drawn plain.</summary>
    public string Title { get; }

    /// <summary>"acme/api#1".</summary>
    public string Ref { get; }

    /// <summary>"acme/api#1 · Fix checkout".</summary>
    public string Text { get; }
}
