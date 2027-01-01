namespace Aw.Sindri.Ui.Platform;

/// <summary>A review not sent yet: the person's words, and the id its send goes under, so a send whose answer got lost is not posted twice.</summary>
/// <param name="Body">The review's text.</param>
/// <param name="Verdict">'approve', 'request_changes' or 'comment'.</param>
/// <param name="ClientId">The send's id; empty until the first send.</param>
/// <param name="Head">The commit the person was looking at.</param>
/// <param name="FirstTry">The text of the first send under that id; empty before it.</param>
internal sealed record ReviewDraftPrefs(string Body, string Verdict, string ClientId, string Head, string FirstTry = "")
{
    /// <summary>The most pull requests with a draft kept (the oldest go first).</summary>
    internal const int MaxPulls = 50;
}
