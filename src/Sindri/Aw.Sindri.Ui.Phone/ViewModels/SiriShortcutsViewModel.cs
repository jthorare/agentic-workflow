using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Shortcuts advertised by SindriShortcuts.swift. Each row copies exactly what Siri expects.</summary>
internal sealed class SiriShortcutsViewModel : ObservableObject
{
    private readonly IClipboard _clipboard;

    internal SiriShortcutsViewModel(IClipboard clipboard, Action back)
    {
        _clipboard = clipboard;
        Back = new PhoneCommand(back);
        Phrases =
        [
            Row("Tell Mate in Sindri"),
            Row("What needs me in Sindri"),
            Row("Check reviews in Sindri"),
            Row("Check boards in Sindri"),
            Row("Add a card in Sindri"),
            Row("Start an agent in Sindri"),
        ];
    }

    public PhoneCommand Back { get; }

    public IReadOnlyList<Phrase> Phrases { get; }

    public string? Status
    {
        get;
        private set => Set(ref field, value);
    }

    private Phrase Row(string text) => new(text, new PhoneCommand(async () =>
    {
        Status = null;
        Status = await _clipboard.SetText(text, CancellationToken.None).ConfigureAwait(true) ? "Copied" : "Couldn’t copy the phrase.";
    }));

    internal sealed record Phrase(string Text, PhoneCommand Copy);
}
