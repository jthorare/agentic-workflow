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
            SendChanged();
        }
    }

    /// <summary>True when a part is marked.</summary>
    public bool HasPart => Part is not null;

    /// <summary>The marked part in a few words.</summary>
    public string PartText => Part is { } part ? FaultText.Short(part) : string.Empty;

    /// <summary>Where the outline stands: the marked part, before that the part under the pointer.</summary>
    public PartBox? Outline { get; private set => Set(ref field, value); }

    /// <summary>The picture of the page, or null when none shows it.</summary>
    public PagePicture? Picture
    {
        get;
        private set
        {
            Set(ref field, value);
            SendsPicture = value is not null;
            OnChanged(nameof(HasPicture));
        }
    }

    /// <summary>True when there is a picture to send or leave out.</summary>
    public bool HasPicture => Picture is not null;

    /// <summary>True when the picture goes along.</summary>
    public bool SendsPicture
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(PictureText));
            OnChanged(nameof(PictureLabel));
        }
    }

    /// <summary>What is said under the picture.</summary>
    public string PictureText => SendsPicture ? Labels.FaultWithPicture : HasPicture ? Labels.FaultPictureLeftOut : Labels.FaultNoPicture;

    /// <summary>The words of the picture's button.</summary>
    public string PictureLabel => SendsPicture ? Labels.FaultLeavePicture : Labels.FaultTakePicture;

    /// <summary>What went wrong, or empty.</summary>
    public string Problem { get; private set => Set(ref field, value); } = string.Empty;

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
        (Part, Picture, Outline, Problem, Details) = (null, null, null, string.Empty, string.Empty);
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

        _sender = null;   // why: another fault never goes on under the key of one that failed before
        (Part, Picture, Outline, Details) = (part, picture, part.Box, FaultText.Details(part));
        return true;
    }

    /// <summary>Leaves the picture out, or takes it along again.</summary>
    internal void TogglePicture() => SendsPicture = HasPicture && !SendsPicture;

    /// <summary>Takes the picture away for good: the form can't show it, and nobody sends what they didn't see.</summary>
    internal void DropPicture() => Picture = null;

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
