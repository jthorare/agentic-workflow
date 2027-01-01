namespace Aw.Sindri.Ui.Phone.Reviews;

/// <summary>The commit a person looks at. A send names exactly this, whatever is read while the phone asks for its owner.</summary>
/// <param name="Repo">owner/name.</param>
/// <param name="Number">The pull request.</param>
/// <param name="Head">The full sha.</param>
/// <param name="Branch">The branch.</param>
/// <param name="Base">The branch it goes into.</param>
/// <param name="Author">Who opened it.</param>
/// <param name="IsYours">Whether that is the owner: GitHub then takes a comment only.</param>
internal sealed record ReviewTarget(string Repo, int Number, string Head, string Branch, string Base, string Author, bool IsYours)
{
    internal string Ref => ReviewWords.Ref(Repo, Number);
}
