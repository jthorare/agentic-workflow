using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>
/// Marks a fault on a running page (issue 7048): the person turns marking on, clicks a part, writes a sentence and sends it to a new card or to the agent of a card.
/// The page of the Workshop makes one, lays the mark layer over its web view and puts the fault form beside it. Nothing the page answers starts anything: only the person's press sends.
/// </summary>
/// <param name="api">Sindri's API.</param>
/// <param name="url">Sindri's address now, or null.</param>
/// <param name="page">The running page.</param>
/// <param name="clock">The clock.</param>
internal sealed partial class FaultMarkViewModel(ISindriApi api, Func<Uri?> url, IMarkablePage page, TimeProvider clock) : ObservableObject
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
        }
    }

    /// <summary>True while marking is off.</summary>
    public bool CanMark => !IsMarking;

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
            SendChanged();
        }
    }

    /// <summary>True when a part is marked.</summary>
    public bool HasPart => Part is not null;

    /// <summary>The marked part in a few words.</summary>
    public string PartText => Part is { } part ? FaultText.Short(part) : string.Empty;

    /// <summary>Where the outline stands: the marked part, before that the part under the pointer.</summary>
    public PartBox? Outline { get; private set => Set(ref field, value); }

    /// <summary>The picture that goes with the fault, or null.</summary>
    public PagePicture? Picture
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(PictureText));
        }
    }

    /// <summary>Whether a picture goes along.</summary>
    public string PictureText => Picture is null ? Labels.FaultNoPicture : Labels.FaultWithPicture;

    /// <summary>What went wrong, or empty.</summary>
    public string Problem { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Turns marking on.</summary>
    /// <param name="cancellationToken">Cancels the reads of the boards.</param>
    /// <returns>When the boards are read.</returns>
    internal async Task Start(CancellationToken cancellationToken)
    {
        if (IsMarking)
        {
            return;
        }

        (Problem, SentText, SentCard) = (string.Empty, string.Empty, null);
        IsMarking = true;
        await LoadBoards(cancellationToken).ConfigureAwait(true);
    }

    /// <summary>Turns marking off. The sentence stays for the next time.</summary>
    internal void Stop()
    {
        if (!IsMarking)
        {
            return;
        }

        _round++;
        _next = null;
        (Part, Picture, Outline, Problem) = (null, null, null, string.Empty);
        IsMarking = false;
        Stopped?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Outlines the part under the pointer until one is marked. While the page answers, only the newest point waits.</summary>
    /// <param name="across">How far across the page, 0 to 1.</param>
    /// <param name="down">How far down the page, 0 to 1.</param>
    /// <param name="cancellationToken">Cancels the question.</param>
    /// <returns>When no point waits.</returns>
    internal async Task Hover(double across, double down, CancellationToken cancellationToken)
    {
        _next = (across, down);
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
                var part = await Ask(x, y, cancellationToken).ConfigureAwait(true);
                if (round == _round && !HasPart)
                {
                    Outline = part?.Box;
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
    internal async Task<bool> Mark(double across, double down, CancellationToken cancellationToken)
    {
        if (!IsMarking || IsSending)
        {
            return false;
        }

        var round = ++_round;
        var part = await Ask(across, down, cancellationToken).ConfigureAwait(true);
        var picture = part is null ? null : await TakePicture(cancellationToken).ConfigureAwait(true);
        if (round != _round)
        {
            return false;   // why: Esc or a newer click came first
        }

        Problem = part is null ? Labels.FaultNoPart : string.Empty;
        if (part is null)
        {
            return false;
        }

        (Part, Picture, Outline) = (part, picture, part.Box);
        return true;
    }

    private async Task<MarkedPart?> Ask(double across, double down, CancellationToken cancellationToken) =>
        MarkedPart.Read(await Within(ct => page.Run(PagePartScript.At(across, down), ct), cancellationToken).ConfigureAwait(true));

    private async Task<PagePicture?> TakePicture(CancellationToken cancellationToken) =>
        await Within(page.Picture, cancellationToken).ConfigureAwait(true) is { IsBlank: false } picture ? picture : null;

    // why: a page in an endless loop never answers, and the person must still be able to stop
    private async Task<T?> Within<T>(Func<CancellationToken, Task<T?>> ask, CancellationToken cancellationToken)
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
            return null;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;   // why: the page's view gave up by itself, such as when it closes
        }
    }
}
