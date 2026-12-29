using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Sign in with a key: the line to put on a computer that takes no passwords.</summary>
internal sealed class KeyLineViewModel : ObservableObject
{
    /// <summary>The screen.</summary>
    /// <param name="computer">Which computer.</param>
    /// <param name="line">The phone's public key line.</param>
    /// <param name="clipboard">Where Copy puts it.</param>
    /// <param name="connect">What Connect does.</param>
    /// <param name="back">What Back does.</param>
    internal KeyLineViewModel(Computer computer, string line, IClipboard clipboard, Func<Task> connect, Action back)
    {
        (Name, Line, Connect, Back) = (computer.Name, line, new PhoneCommand(connect), new PhoneCommand(back));
        Copy = new PhoneCommand(async () =>
        {
            var copied = await clipboard.SetText(Line, CancellationToken.None).ConfigureAwait(true);
            (CopyLabel, Problem) = copied ? (PhoneLabels.Copied, null) : (PhoneLabels.CopyLine, PhoneLabels.CopyRefused);
            if (!copied)
            {
                Say(PhoneLabels.CopyRefused);
            }
        });
    }

    /// <summary>Gets what speaks the problem of a press: the same words again change nothing on the screen.</summary>
    internal Action<string> Say { get; init; } = static _ => { };

    /// <summary>Gets the computer's name.</summary>
    public string Name { get; }

    /// <summary>Gets the line.</summary>
    public string Line { get; }

    /// <summary>Gets the words on the copy button.</summary>
    public string CopyLabel
    {
        get;
        private set => Set(ref field, value);
    } = PhoneLabels.CopyLine;

    /// <summary>Gets what went wrong with the copy, or null.</summary>
    public string? Problem
    {
        get;
        private set => Set(ref field, value);
    }

    /// <summary>Gets what Copy does.</summary>
    public PhoneCommand Copy { get; }

    /// <summary>Gets what Connect does.</summary>
    public PhoneCommand Connect { get; }

    /// <summary>Gets what Back does.</summary>
    public PhoneCommand Back { get; }
}
