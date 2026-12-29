namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The words of marking a fault on a running page (issue 7048).</summary>
internal static partial class Labels
{
    public const string FaultMark = "Mark a fault";
    public const string FaultMarkStop = "Stop marking";
    public const string FaultMarkHint = "Click the part that is wrong, or go to it with Tab and press Enter. Esc stops.";
    public const string FaultLayerName = "The page, to mark a part of it";
    public const string FaultNoPart = "Couldn't name that part. Click it again, or click a part next to it.";
    public const string FaultNoneInView = "No part is in view that the keyboard can go to.";
    public const string FaultPageWent = "The page went on or loaded again, so marking stopped.";
    public const string FaultPageClosed = "The page closed, so marking stopped.";
    public const string FaultPageSilent = "The page doesn't answer, so marking stopped.";
    public const string FaultSentenceName = "What is wrong?";
    public const string FaultSentencePrompt = "Such as: this button does nothing";
    public const string FaultTargetLabel = "Goes to";
    public const string FaultBoardLabel = "Board";
    public const string FaultNewCard = "A new card";
    public const string FaultAddAndStart = "Make the card and start";
    public const string FaultAddOnly = "Only make the card";
    public const string FaultSendToAgent = "Send to its agent";
    public const string FaultOpenCard = "Open the card";
    public const string FaultWithPicture = "Look at the picture before you send it. Sindri doesn't check a picture for secrets. The text gets a line that says where the picture is kept.";
    public const string FaultNoPicture = "Without a picture: none could be taken that shows the page.";
    public const string FaultPictureLeftOut = "Goes without the picture.";
    public const string FaultLeavePicture = "Leave the picture out";
    public const string FaultTakePicture = "Send the picture too";
    public const string FaultPictureName = "The picture of the page";
    public const string FaultDetailsLabel = "Goes along with it. You can change it.";
    public const string FaultPictureLarge = "Show the picture large";
    public const string FaultPictureSmall = "Close the large picture";
    public const string FaultTextKept = "You changed the text of the marked part. Send it, or undo your changes to mark another part.";
    public const string FaultTextUndo = "Undo my changes";
    public const string FaultDismiss = "Close";
    public const string FaultNoted = "It is in the notes of the issue's card.";
    public const string FaultPictureLost = "The picture couldn't be kept, so it went without one.";
    public const string FaultCardMade = "The card is made.";
    public const string FaultNotConnected = "Sindri is not running, so there is nowhere to send this.";
    public const string FaultNoBoard = "There is no board yet. Make one on Home first.";

    /// <summary>What became of a fault that went to the agent of a card.</summary>
    /// <param name="outcome">The wake call's outcome.</param>
    /// <returns>The words.</returns>
    internal static string FaultTold(string outcome) => outcome switch
    {
        "started" or "resumed" => "The card's agent started with it.",
        "delivered" or "answered" => "The card's agent has it.",
        "queued" => CardWaitingSentence,
        _ => "Sindri can't tell if the agent got it. Look at the agent's terminal.",
    };
}
