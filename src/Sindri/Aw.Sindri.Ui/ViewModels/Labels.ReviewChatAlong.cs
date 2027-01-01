namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The words of a chat that goes along (issue 2980).</summary>
internal static partial class Labels
{
    internal static string ReviewChatAlong(string from, string to) => "This chat came along from " + from + ". Your next message tells it about " + to + ".";

    internal static string ReviewChatSubject(string reference, string url) => "We are now on pull request " + reference + " (" + url + ").";
}
