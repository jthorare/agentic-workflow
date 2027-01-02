namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <content>The button beside the card's row, which opens its agent without opening the card.</content>
internal sealed partial class PhoneBoardCard
{
    PhoneCommand? IListed.Act => HasAgent ? OpenAgent : null;

    string IListed.ActName => $"Open the agent of {Title}";

    /// <summary>Gets what shows its agent's session from the list, where the session isn't looked up yet.</summary>
    public PhoneCommand OpenAgent => field ??= new PhoneCommand(() => _taps.Agent(this));

    // why: a linked session may have ended, so it counts only while the card says that its agent works or asks
    private bool HasAgent => Session is not null || Facts.LiveSession is not null
        || (Facts.Sessions.Count > 0 && (!IsStored || Face.IsRunning || Face.NeedsYou));
}
