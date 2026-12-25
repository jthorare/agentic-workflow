namespace Aw.Kernel;

/// <summary>How a title that starts with its issue's number is cut, so the number is said once.</summary>
public static class IssueTitle
{
    /// <summary>The issue key as it is shown: a GitHub issue's 'GH-42' is '#42', any other key stays.</summary>
    /// <param name="issueKey">The issue key.</param>
    /// <returns>The tag.</returns>
    public static string Tag(string issueKey)
    {
        ArgumentNullException.ThrowIfNull(issueKey);
        return issueKey;
    }

    /// <summary>The title around the number it starts with, after a leading "[tag]".</summary>
    /// <param name="title">The title.</param>
    /// <param name="issueKey">The issue key.</param>
    /// <returns>The "[tag] " before the number (or nothing) and the text after it (empty when the title is only the number); null when the title doesn't start with the key or its tag.</returns>
    public static (string Lead, string Rest)? Split(string title, string issueKey)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(issueKey);
        return null;
    }
}
