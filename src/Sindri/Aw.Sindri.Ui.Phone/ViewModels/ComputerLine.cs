using System.Globalization;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What a computer's row says: where it is and how it stands.</summary>
internal static class ComputerLine
{
    /// <summary>Gives the words and the dot's colour.</summary>
    /// <param name="saved">The computer.</param>
    /// <param name="state">Where its link stands.</param>
    /// <param name="now">The phone's local time.</param>
    /// <param name="dayFirst">True where the region writes the day before the month.</param>
    /// <returns>Each apart, as the list gives the address and the status a line of their own where one line is too short.</returns>
    internal static (string Address, string Status, PhoneTone Tone) For(SavedComputer saved, LinkState state, DateTimeOffset now, bool dayFirst)
    {
        var (words, tone) = state switch
        {
            { Phase: LinkPhase.Connected } => ("connected", PhoneTone.Ok),
            { Phase: LinkPhase.Failed, Failure: LinkFailure.HostKeyChanged or LinkFailure.ComputerChanged or LinkFailure.SavedIdentityUnreadable } => (FailureText.Short(state.Failure.Value), PhoneTone.Error),
            { Phase: LinkPhase.Failed, Failure: { } failure } => (FailureText.Short(failure), PhoneTone.Warning),
            { Phase: LinkPhase.Idle } => (Last(saved.LastConnected, now, dayFirst), PhoneTone.Neutral),
            { Phase: LinkPhase.Reconnecting or LinkPhase.CheckingLink } => ("reconnecting", PhoneTone.Warning),
            _ => ("connecting", PhoneTone.Warning),
        };
        return ($"{saved.Computer.User}@{saved.Computer.Host}", words, tone);
    }

    private static string Last(DateTimeOffset? connected, DateTimeOffset now, bool dayFirst)
    {
        if (connected is not { } then)
        {
            return "never connected";
        }

        var day = then.ToOffset(now.Offset).Date;
        var format = dayFirst ? "d MMM" : "MMM d";
        if (day.Year != now.Year)
        {
            format += dayFirst ? " yyyy" : ", yyyy";
        }

        return (now.Date - day).Days switch
        {
            <= 0 => "last connected today",
            1 => "last connected yesterday",
            _ => $"last connected {day.ToString(format, CultureInfo.InvariantCulture)}",
        };
    }
}
