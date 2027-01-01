namespace Aw.Sindri.Core.Boards;

/// <summary>Says why nothing was typed to an agent, or not sent.</summary>
public static class CardReplyRefusals
{
    /// <summary>What a person reads when the text was typed and Enter was not pressed (<see cref="CardReplySend.NotEntered"/>).</summary>
    public const string NotEntered = "Your text stands in the agent's input box. Sindri did not press Enter, because it can't tell the box from a question. Open the agent's terminal and press Enter yourself.";

    /// <summary>The reason in words for a person.</summary>
    /// <param name="sent">What became of the line.</param>
    /// <returns>The reason, or null when something was typed or the terminal just took no input.</returns>
    public static string? Reason(CardReplySend sent) => sent switch
    {
        CardReplySend.Asking => "The agent is asking you to pick an option. Open its terminal to answer.",
        CardReplySend.Draft => "A draft stands in the agent's input box. Send or clear it in its terminal, then send your message again.",
        CardReplySend.NoLetters => "The agent's prompt reads letters as commands (vim keys) and did not go back to text. In its terminal press i (after Escape when it shows VISUAL), then send your message again.",
        CardReplySend.Refused or CardReplySend.Sent or CardReplySend.Unknown or CardReplySend.Unchecked or CardReplySend.NotEntered => null,
        _ => null,
    };
}
