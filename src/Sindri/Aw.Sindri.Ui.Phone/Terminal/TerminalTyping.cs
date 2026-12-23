using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.Phone.Terminal;

/// <summary>
/// What a person sends into one terminal: keys, and text of more than one line, which they are asked about first. It all goes over the link that drew the
/// picture on screen, in the order it was made. A link that drops takes its keys with it, so nothing typed here can reach the next one.
/// </summary>
internal sealed class TerminalTyping
{
    private readonly Action<string?> _say;
    private readonly CancellationToken _whileOpen;
    private readonly TextBlock _question = new() { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new(16, 0, 8, 0) };
    private readonly DockPanel _ask = new() { IsVisible = false, Margin = new(0, 0, 0, 4) };
    private (ITerminalLink Link, string Text, bool Copied)? _asked;   // Copied: it came from the clipboard
    private Task _sending = Task.CompletedTask;

    internal TerminalTyping(Action<string?> say, CancellationToken whileOpen)
    {
        (_say, _whileOpen) = (say, whileOpen);
        Input = new TerminalInput(Send, text => Offer(text, copied: false), () => _ = Paste()) { Enabled = false };
        BuildQuestion();
    }

    /// <summary>Gets the box and the key bar.</summary>
    internal TerminalInput Input { get; }

    /// <summary>Gets the row that asks before more than one line is sent.</summary>
    internal Control Question => _ask;

    /// <summary>Gets the link that takes what is typed, or null while nothing can be typed.</summary>
    internal ITerminalLink? Link { get; private set; }

    internal void Use(ITerminalLink? link)
    {
        Link = link;
        Input.Enabled = link is not null;
        if (link is null)
        {
            Ask(question: null);
        }
    }

    internal void Send(string message)
    {
        if (Link is { } link)
        {
            _say(null);   // what was said about the last key or paste is over
            _sending = After(_sending, link, message);
        }
    }

    private async Task After(Task before, ITerminalLink link, string message)
    {
        // why: one send that failed must not stop every key after it
        await before.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
        try
        {
            _ = await link.Send(message, _whileOpen).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // the view was closed
        }
    }

    private async Task Paste()
    {
        Ask(question: null);   // the tap is about what is on the clipboard now
        var link = Link;
        if (link is null || TopLevel.GetTopLevel(_ask)?.Clipboard is not { } clipboard)
        {
            return;
        }

        var text = await clipboard.TryGetTextAsync().ConfigureAwait(true);

        // why: iOS may ask first, and the link can drop meanwhile
        if (text is { Length: > 0 } && ReferenceEquals(link, Link))
        {
            Offer(text, copied: true);
        }
    }

    // Sends one line, and asks about more than one.
    private void Offer(string text, bool copied)
    {
        Ask(question: null);
        if (Link is not { } link || text.Trim('\r', '\n').Length == 0)
        {
            return;
        }

        if (System.Text.Encoding.UTF8.GetByteCount(text) > TerminalSocketMessages.MaxPasteBytes)
        {
            _say("That is too long to paste.");
            return;
        }

        // why: nothing shows what is about to be sent, and a shell without bracketed paste runs every line. A lone line goes in without its end
        var lines = text.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n').Length;
        if (lines == 1)
        {
            Send(TerminalSocketMessages.Paste(text.TrimEnd('\r', '\n')));
            return;
        }

        _asked = (link, text, copied);
        Ask(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Paste {lines} lines?"));
    }

    private async Task Agreed()
    {
        if (_asked is not { } asked)
        {
            return;
        }

        Ask(question: null);   // one tap sends once
        var same = !asked.Copied || (TopLevel.GetTopLevel(_ask)?.Clipboard is { } clipboard
            && string.Equals(await clipboard.TryGetTextAsync().ConfigureAwait(true), asked.Text, StringComparison.Ordinal));
        if (!ReferenceEquals(asked.Link, Link))
        {
            return;   // the link dropped or the view closed, before the tap or while the clipboard was read
        }

        if (same)
        {
            Send(TerminalSocketMessages.Paste(asked.Text));
        }
        else
        {
            _say("The clipboard changed, so nothing was pasted.");
        }
    }

    private void BuildQuestion()
    {
        var yes = new Button { Content = "Paste", MinHeight = 44, Margin = new(0, 0, 8, 0) };
        var no = new Button { Content = "Cancel", MinHeight = 44, Margin = new(0, 0, 16, 0) };
        AutomationProperties.SetName(yes, "Paste the lines");
        AutomationProperties.SetName(no, "Cancel the paste");
        (yes.Focusable, no.Focusable) = (false, false);
        yes.Click += (_, _) => _ = Agreed();
        no.Click += (_, _) => Ask(question: null);
        foreach (var button in new[] { no, yes })
        {
            DockPanel.SetDock(button, Dock.Right);
            _ask.Children.Add(button);
        }

        _ask.Children.Add(_question);
    }

    private void Ask(string? question)
    {
        (_question.Text, _ask.IsVisible) = (question, question is not null);
        _asked = question is null ? null : _asked;
    }
}
