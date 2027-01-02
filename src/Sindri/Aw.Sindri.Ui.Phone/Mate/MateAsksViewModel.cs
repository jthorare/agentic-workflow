using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Mate;

/// <summary>The questions of the cards' agents that wait for the Mate. They are read while the tab shows; a typed answer stays when they are read again.</summary>
internal sealed class MateAsksViewModel : ObservableObject, IDisposable
{
    private static readonly TimeSpan _pace = TimeSpan.FromSeconds(10);

    private readonly MatePorts _ports;
    private CancellationTokenSource? _running;
    private bool _unsupported;

    /// <summary>The questions of one computer.</summary>
    /// <param name="ports">The computer.</param>
    internal MateAsksViewModel(MatePorts ports)
    {
        _ports = ports;
    }

    /// <summary>Gets the open questions, the oldest first.</summary>
    public IReadOnlyList<MateAskCardViewModel> Items
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasAny));
            OnChanged(nameof(Banner));
        }
    } = [];

    /// <summary>Gets a value indicating whether one is open.</summary>
    public bool HasAny => Items.Count > 0;

    /// <summary>Gets the words of the button that opens them.</summary>
    public string Banner => $"{Count} for the Mate";

    /// <summary>Gets how many there are, in words.</summary>
    public string Count => Items.Count == 1 ? "1 question" : $"{Items.Count} questions";

    /// <summary>Gets what became of the last answer, or null.</summary>
    public string? Status { get; private set => Set(ref field, value); }

    /// <summary>The tab came onto the screen or left it.</summary>
    /// <param name="on">Whether it shows with the link up.</param>
    internal void Shown(bool on)
    {
        if (on && _running is null && !_unsupported)
        {
            _running = new CancellationTokenSource();
            _ = Watch(_running.Token);
        }
        else if (!on && _running is { } stopped)
        {
            _running = null;
            stopped.Cancel();
            stopped.Dispose();
        }
    }

    /// <summary>Forgets what the last answer came to, and the questions that only a typed answer kept here.</summary>
    internal void Forget()
    {
        Status = null;
        Items = [.. Items.Where(static i => !i.IsGone)];
    }

    public void Dispose()
    {
        _running?.Cancel();
        _running?.Dispose();
        _running = null;
    }

    private async Task Watch(CancellationToken stop)
    {
        try
        {
            while (!stop.IsCancellationRequested && !_unsupported)
            {
                await ReadOnce(stop).ConfigureAwait(true);
                await Task.Delay(_pace, _ports.Clock, stop).ConfigureAwait(true);
            }
        }
        catch (OperationCanceledException)
        {
            // why: the tab was left
        }
    }

    private async Task ReadOnce(CancellationToken stop)
    {
        var read = await _ports.Asks(stop).ConfigureAwait(true);
        stop.ThrowIfCancellationRequested();
        if (read.IsError)
        {
            // why: nobody asked for this list, so an older Sindri without it is no news; what was read before stays
            _unsupported = _ports.Mismatch(read.Error, string.Empty) is not null;
            return;
        }

        Take([.. read.Value.Where(static a => string.Equals(a.Status, "waiting", StringComparison.Ordinal)).OrderBy(static a => a.AskedAt)]);
    }

    private void Take(IReadOnlyList<MateAskView> open)
    {
        var ids = open.Select(static a => a.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var item in Items)
        {
            item.IsGone = !item.IsSending && !ids.Contains(item.Id);
        }

        // why: a card that stays is the same object, so that the box being typed in is not made anew
        var known = Items.ToDictionary(static i => i.Id, StringComparer.Ordinal);
        MateAskCardViewModel[] next =
        [
            .. Items.Where(i => (i.IsGone && i.Reply.Length > 0) || (i.IsSending && !ids.Contains(i.Id))),
            .. open.Select(a => known.GetValueOrDefault(a.Id) ?? new MateAskCardViewModel(_ports, a, Answered)),
        ];
        if (!next.SequenceEqual(Items))
        {
            Items = next;
        }
    }

    private void Answered(MateAskCardViewModel card)
    {
        Items = [.. Items.Where(i => i != card)];
        Status = "Answer sent.";
    }
}
