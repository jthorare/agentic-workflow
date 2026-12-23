namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The words of a card's page.</summary>
internal static class CardLabels
{
    internal const string Checking = "Checking where a reply goes…";

    internal const string ToTerminal = "Goes to the agent's terminal, as one line.";

    internal const string Busy = "Another reply is on its way to the agent.";

    internal const string AsksNow = "The agent asks a question now. Answer it in Needs You.";

    internal const string Uncertain = "Sindri can't tell whether the last reply reached the agent. Look at the agent's terminal before you send another one.";

    internal const string NoAnswer = "The computer didn't answer, so your reply may have arrived. Your text is still here. Sending the same text again never delivers it twice.";

    internal const string Delivered = "Your reply arrived.";

    internal const string Sent = "Your reply was sent. Look at the agent's terminal to see that it arrived.";

    internal const string Released = "Released. Nothing was sent. If the agent didn't get your last reply, send it again.";

    internal const string ReleaseNoAnswer = "The computer didn't answer, so this phone can't tell whether the reply was released.";

    internal const string LinkFailed = "This phone couldn't open the page.";

    internal const string Gone = "This card left the column. Pick another from the list.";

    internal static string Moved(string column) => $"Moved to {column}. Pick another from the list.";

    internal static string NotRead(string why) => $"The replies couldn't be read: {why}";
}
