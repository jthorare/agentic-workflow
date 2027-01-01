using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Reviews;

/// <summary>One of the panels. It stays folded or open while its lines are read again.</summary>
internal sealed class PhoneReviewPanel : ObservableObject
{
    internal PhoneReviewPanel(string id, string title, bool isOpen)
    {
        (Id, Title, IsOpen) = (id, title, isOpen);
        Toggle = new PhoneCommand(() => IsOpen = !IsOpen);
    }

    public string Title { get; }

    /// <summary>Gets what it says while it is folded.</summary>
    public string Summary { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Gets why it has no lines, or null.</summary>
    public string? Note { get; private set => Set(ref field, value); }

    public IReadOnlyList<PhoneReviewLine> Lines { get; private set => Set(ref field, value); } = [];

    public bool IsOpen
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(Spoken));
        }
    }

    public string Spoken => string.Join(", ", new[] { Title, Summary, IsOpen ? "open" : "folded" }.Where(static t => t.Length > 0));

    public PhoneCommand Toggle { get; }

    internal string Id { get; }

    internal void Show(string summary, string? note, IReadOnlyList<PhoneReviewLine> lines)
    {
        (Summary, Note, Lines) = (summary, note, lines);
        OnChanged(nameof(Spoken));
    }
}
