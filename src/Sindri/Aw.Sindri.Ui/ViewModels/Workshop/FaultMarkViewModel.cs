using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>
/// Marks a fault on a running page (issue 7048): the person turns marking on, clicks a part, writes a sentence and sends it to a new card or to the agent of a card.
/// The page of the Workshop makes one, lays the mark layer over its web view and puts the fault form beside it. Nothing the page answers starts anything: only the person's press sends.
/// </summary>
/// <param name="api">Sindri's API.</param>
/// <param name="url">Sindri's address now, or null.</param>
/// <param name="page">The running page now, or null.</param>
/// <param name="clock">The clock.</param>
internal sealed partial class FaultMarkViewModel(ISindriApi api, Func<Uri?> url, Func<IMarkablePage?> page, TimeProvider clock) : ObservableObject
{
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(2);

    private (double Across, double Down)? _next;
    private bool _looking;
    private int _round;

    /// <summary>Raised when marking ends, so the page takes the keyboard again.</summary>
    public event EventHandler? Stopped;

    /// <summary>True while the layer lies over the page.</summary>
    public bool IsMarking
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(CanMark));
            OnChanged(nameof(ShowsHint));
            OnChanged(nameof(IsOpen));
        }
    }

    /// <summary>True while the form has something to say: a mark, a problem, or what became of the last fault.</summary>
    public bool IsOpen => IsMarking || Problem.Length > 0 || WasSent;

    /// <summary>True while marking is off and nothing is on its way: a send that ends late must not meet a newer fault.</summary>
    public bool CanMark => !IsMarking && !IsSending;

    /// <summary>True until a part is marked.</summary>
    public bool ShowsHint => IsMarking && !HasPart;

    /// <summary>The marked part, or null.</summary>
    public MarkedPart? Part
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasPart));
            OnChanged(nameof(PartText));
            OnChanged(nameof(ShowsHint));
            OnChanged(nameof(IsTextChanged));
            SendChanged();
        }
    }

    /// <summary>True when a part is marked.</summary>
    public bool HasPart => Part is not null;

    /// <summary>The marked part in a few words.</summary>
    public string PartText => Part is { } part ? FaultText.Short(part) : string.Empty;

    /// <summary>Where the outline stands: the marked part, before that the part under the pointer.</summary>
    public PartBox? Outline { get; private set => Set(ref field, value); }

    /// <summary>What went wrong, or empty.</summary>
    public string Problem
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(IsOpen));
        }
    } = string.Empty;

    /// <summary>Turns marking on.</summary>
    /// <param name="cancellationToken">Cancels the reads of the boards.</param>
    /// <returns>When the boards are read.</returns>
    internal async Task Start(CancellationToken cancellationToken)
    {
        if (!CanMark)
        {
            return;
        }

        (Problem, SentText, SentCard) = (string.Empty, string.Empty, null);
        IsMarking = true;
        TakeDraft();
        _ = Follow(cancellationToken);
        await LoadBoards(cancellationToken).ConfigureAwait(true);
    }

    /// <summary>Turns marking off. The sentence stays for the next time, and so does a mark whose text the person changed.</summary>
    internal void Stop()
    {
        if (!IsMarking)
        {
            return;
        }

        _round++;
        Forget();
        KeepDraft();
        (Part, Picture, Outline, Problem, Details) = (null, null, null, string.Empty, string.Empty);
        IsMarking = false;
        Stopped?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Ends marking because of the page: it went on, closed or doesn't answer.</summary>
    /// <param name="why">One line for the person.</param>
    internal void End(string why)
    {
        if (IsMarking)
        {
            Stop();
            Problem = why;
        }
    }

    /// <summary>Closes the form after marking, with its last line.</summary>
    internal void Dismiss()
    {
        if (!IsMarking)
        {
            (Problem, SentText, SentCard) = (string.Empty, string.Empty, null);
        }
    }

    /// <summary>Outlines the part under the pointer until one is marked. While the page answers, only the newest point waits.</summary>
    /// <param name="across">How far across the page, 0 to 1.</param>
    /// <param name="down">How far down the page, 0 to 1.</param>
    /// <param name="cancellationToken">Cancels the question.</param>
    /// <returns>When no point waits.</returns>
    internal async Task Hover(double across, double down, CancellationToken cancellationToken)
    {
        (_next, _number, Near) = ((across, down), null, string.Empty);
        if (_looking)
        {
            return;
        }

        _looking = true;
        try
        {
            while (_next is var (x, y) && IsMarking && !HasPart)
            {
                _next = null;
                var round = _round;
                var script = PagePartScript.At(x, y);
                var part = await Ask(script, cancellationToken).ConfigureAwait(true);
                if (round == _round && !HasPart && _number is null)
                {
                    (Outline, _shown) = (part?.Box, script);
                }
            }
        }
        finally
        {
            _looking = false;
        }
    }

    /// <summary>Marks the part under a point, and takes the picture.</summary>
    /// <param name="across">How far across the page, 0 to 1.</param>
    /// <param name="down">How far down the page, 0 to 1.</param>
    /// <param name="cancellationToken">Cancels the question.</param>
    /// <returns>True when a part is marked.</returns>
    internal Task<bool> Mark(double across, double down, CancellationToken cancellationToken) => Mark(PagePartScript.At(across, down), (across, down), cancellationToken);

    private async Task<bool> Mark(string script, (double Across, double Down)? point, CancellationToken cancellationToken)
    {
        if (!TakesMark())
        {
            return false;
        }

        var round = ++_round;
        var part = await Ask(script, cancellationToken).ConfigureAwait(true);
        if (point is null && IsOther(part, script, round))
        {
            return false;
        }

        var picture = part is null ? null : await TakePicture(part.Box, cancellationToken).ConfigureAwait(true);
        if (round != _round || KeepsText())
        {
            return false;   // why: Esc, a newer click or the person's own words came first
        }

        Problem = part is null ? Labels.FaultNoPart : string.Empty;
        if (part is null)
        {
            return false;
        }

        _sender = null;   // why: another fault never goes on under the key of one that failed before
        _made = FaultText.Details(part);
        (Part, Picture, Outline, Details) = (part, picture, part.Box, _made);
        Forget();
        (_shown, _view) = (Again(part, point) ?? script, part.View);
        return true;
    }

    // a part with a name of its own is asked for by it, because it can move away from the point
    private static string? Again(MarkedPart part, (double Across, double Down)? point)
    {
        var (across, down) = point ?? (part.Box.Left + (part.Box.Width / 2), part.Box.Top + (part.Box.Height / 2));
        return part.Id.Length + part.TestId.Length > 0 ? PagePartScript.Again(across, down, part) : null;
    }

    // why: a page in an endless loop never answers, so marking it ends; an older question's silence says nothing about a newer mark
    private async Task<MarkedPart?> Ask(string script, CancellationToken cancellationToken)
    {
        var round = _round;
        return MarkedPart.Read(await Within(ct => Run(script, ct), Silent, cancellationToken).ConfigureAwait(true));

        void Silent()
        {
            if (round == _round)
            {
                End(Labels.FaultPageSilent);
            }
        }
    }

    private Task<string?> Run(string script, CancellationToken cancellationToken) => page()?.Run(script, cancellationToken) ?? Task.FromResult<string?>(null);

    private async Task<T?> Within<T>(Func<CancellationToken, Task<T?>> ask, Action silent, CancellationToken cancellationToken)
        where T : class
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        try
        {
            return await ask(limit.Token).WaitAsync(_patience, clock, cancellationToken).ConfigureAwait(true);
        }
        catch (TimeoutException)
        {
            await limit.CancelAsync().ConfigureAwait(true);
            silent();
            return null;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;   // why: the page's view gave up by itself, such as when it closes
        }
    }
}
