namespace Aw.Sindri.Ui.Phone.Terminal;

/// <summary>What a person is told when a live view ends.</summary>
internal static class LiveEndWords
{
    /// <summary>The words of one end.</summary>
    /// <param name="end">How it ended.</param>
    /// <returns>A sentence.</returns>
    internal static string Words(this LiveEnd end) => end switch
    {
        LiveEnd.Gone => "This session ended.",
        LiveEnd.NoAnswer => "Your computer didn't answer in time.",
        LiveEnd.NoTerminal => "This session has no terminal to show.",
        LiveEnd.AccessEnded => "This phone's access ended. Pair it again on the computer.",
        LiveEnd.RemoteOff => "Remote access is off on the computer.",
        LiveEnd.TooMany => "The computer has too many terminals open. Close one there.",
        LiveEnd.Dropped => "The live view stopped.",
        _ => "The live view stopped.",
    };
}
