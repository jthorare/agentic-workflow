using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Aw.Sindri.Ui.Phone.Layout;
using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.Phone.Terminal;

/// <summary>
/// What a person sends into one terminal: keys, and text of more than one line, which they are asked about first. It all goes over the link that drew the
/// picture on screen, in the order it was made. A link that drops takes its keys with it, so nothing typed here can reach the next one.
/// </summary>
internal sealed class TerminalTyping
{
    private const string DidNotGoOut = "Your last key or paste didn't go out.";
    private readonly Action<string?> _say;
    private readonly Action _typed;
    private readonly CancellationToken _whileOpen;
    private readonly TextBlock _question = new() { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new(16, 0, 8, 0) };
    private readonly BesideOrUnder _ask = new() { IsVisible = false, Spacing = 4, Margin = new(0, 0, 0, 4) };
    private (ITerminalLink Link, string Text)? _asked;   // kept only while the question is open
    private Task _sending = Task.CompletedTask;

    internal TerminalTyping(Action<string?> say, Action typed, CancellationToken whileOpen)
    {
        (_say, _typed, _whileOpen) = (say, typed, whileOpen);
        Input = new TerminalInput(Type, Offer, () => _ = Paste()) { Enabled = false };
        BuildQuestion();
    }

    /// <summary>Gets the box and the key bar.</summary>
    internal TerminalInput Input { get; }

    /// <summary>Gets the row that asks before more than one line is sent.</summary>
    internal Control Question => _ask;

    /// <summary>Gets the link that takes what is typed, or null while nothing can be typed.</summary>
    internal ITerminalLink? Link { get; private set; }

    /// <summary>Gets what to say of a key or a paste whose send failed, or null. It is never sent again by itself.</summary>
    internal string? Lost { get; private set; }

    // why: words not yet seen, because no picture is live, stay
    internal void Dismiss()
    {
        if (Lost is not null && Link is not null)
        {
            Lost = null;
            _say(null);
        }
    }

    internal void Use(ITerminalLink? link)
    {
        Link = link;
        Input.Enabled = link is not null;
        if (link is null)
        {
            Ask(question: null);
        }
    }

    internal void Send(string message) => Send(message, typed: false);

    private void Send(string message, bool typed)
    {
        if (Link is { } link)
        {
            _say(null);   // what was said about the last key or paste is over
            _sending = After(_sending, link, message, typed);
        }
    }

    private void Type(string message)
    {
        Lost = null;
        _typed();
        Send(message, typed: true);
    }

    private async Task After(Task before, ITerminalLink link, string message, bool typed)
    {
        // why: one send that failed must not stop every key after it
        await before.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
        try
        {
            if (!await link.Send(message, _whileOpen).ConfigureAwait(true))
            {
                Failed(typed);
            }
        }
        catch (OperationCanceledException) when (_whileOpen.IsCancellationRequested)
        {
            // the view was closed
        }
        catch (OperationCanceledException)
        {
            Failed(typed);   // a send in flight when the socket was aborted
        }
    }

    private void Failed(bool typed)
    {
        if (!typed)
        {
            return;
        }

        Lost = DidNotGoOut;
        if (Link is not null)
        {
            _say(null);   // without a live picture it is said with the next one: what is said now stays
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
            Offer(text);
        }
    }

    // Sends one line, and asks about more than one.
    private void Offer(string text)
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
        var lines = text.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');
        if (lines.Length == 1)
        {
            Type(TerminalSocketMessages.Paste(text.TrimEnd('\r', '\n')));
            return;
        }

        _asked = (link, text);
        Ask(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Paste {lines.Length} lines? It starts with \"{Start(lines)}\"."));
    }

    // The first line that has something on it, cut to what fits beside the buttons.
    private static string Start(string[] lines)
    {
        const int most = 40;
        var line = new System.Globalization.StringInfo((lines.FirstOrDefault(static l => !string.IsNullOrWhiteSpace(l)) ?? string.Empty).Trim());
        return line.LengthInTextElements > most ? line.SubstringByTextElements(0, most) + "\u2026" : line.String;
    }

    private void BuildQuestion()
    {
        var yes = new Button { Content = "Paste", MinHeight = 44, Margin = new(0, 0, 8, 0) };
        var no = new Button { Content = "Cancel", MinHeight = 44, Margin = new(0, 0, 16, 0) };
        AutomationProperties.SetName(yes, "Paste the lines");
        AutomationProperties.SetName(no, "Cancel the paste");
        (yes.Focusable, no.Focusable) = (false, false);
        yes.Click += (_, _) =>
        {
            var asked = _asked;
            Ask(question: null);   // one tap sends once
            if (asked is { } shown && ReferenceEquals(shown.Link, Link))
            {
                Type(TerminalSocketMessages.Paste(shown.Text));   // the text the question was about, whatever the clipboard holds now
            }
        };
        no.Click += (_, _) => Ask(question: null);
        _ask.Children.Add(_question);
        _ask.Children.Add(new WrapPanel { Children = { yes, no } });   // under the question when it would be squeezed beside them
    }

    private void Ask(string? question)
    {
        (_question.Text, _ask.IsVisible) = (question, question is not null);
        _asked = question is null ? null : _asked;
    }
}
