namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The words of sending a review from the pull request page.</summary>
internal static partial class Labels
{
    internal const string ReviewSubmitApprove = "Approve";
    internal const string ReviewSubmitRequestChanges = "Request changes";
    internal const string ReviewSubmitComment = "Comment";
    internal const string ReviewSubmitSend = "Send review";
    internal const string ReviewSubmitCancel = "Cancel";
    internal const string ReviewSubmitOptional = "Text, if you want";
    internal const string ReviewSubmitRequired = "Write what you want to say";
    internal const string ReviewSubmitSending = "Sending…";
    internal const string ReviewSubmitSent = "Your review is on GitHub.";
    internal const string ReviewSubmitAlready = "GitHub already has your first try. What you changed since then was not sent.";
    internal const string ReviewSubmitMoved = "New commits arrived while you were writing. Read them, then press Send again. Your text is kept.";

    internal static string ReviewSubmitHeading(string verdict, string sha7) => verdict switch
    {
        "approve" => "Approve " + sha7,
        "request_changes" => "Request changes on " + sha7,
        _ => "Comment on " + sha7,
    };
}
