using Aw.Kernel;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>What a card is called in one line of text outside its board.</summary>
public static class BoardCardNames
{
    /// <summary>"#42 Title": the card's issue number or key, then its title without a repeat of it; the title alone for a card with no issue.</summary>
    /// <param name="issueKey">The card's issue key, such as "GH-42"; null or empty when it has none.</param>
    /// <param name="title">The card's title.</param>
    /// <returns>The name.</returns>
    public static string Numbered(string? issueKey, string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        if (string.IsNullOrWhiteSpace(issueKey))
        {
            return title;
        }

        var tag = IssueTitle.Tag(issueKey);
        var said = IssueTitle.Split(title, issueKey) is { } cut ? (cut.Lead + cut.Text).TrimEnd() : title;
        return said.Length == 0 ? tag : tag + " " + said;
    }
}
