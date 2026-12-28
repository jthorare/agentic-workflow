namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>One repo Reviews offers to read.</summary>
/// <param name="Repo">owner/name.</param>
internal sealed record ReadPullsOffer(string Repo)
{
    /// <summary>The button's words: "Read pull requests of acme/app".</summary>
    public string Text => Labels.ReadPulls(Repo);
}
