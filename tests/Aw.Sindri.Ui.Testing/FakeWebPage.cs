using Avalonia.Controls;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Testing;

/// <summary>A page of <see cref="FakeWebEngine"/>. Its calls are kept as words; <see cref="Follow"/> is a link on the page, <see cref="Say"/> an answer of the engine.</summary>
internal sealed class FakeWebPage(Func<Uri, bool> mayOpen) : IWebPage, IMarkablePage
{
    private readonly TaskCompletionSource _gone = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly List<string> _calls = [];
    private Control? _surface;

    /// <inheritdoc />
    public event EventHandler<WebPageEventArgs>? Changed;

    /// <summary>What a script in the page answers; nothing by itself.</summary>
    public string? Answer { get; set; }

    /// <summary>The picture of the page; none by itself.</summary>
    public PagePicture? Shows { get; set; }

    /// <summary>When set, the picture comes with it instead of <see cref="Shows"/>.</summary>
    public Task<PagePicture?>? Takes { get; set; }

    /// <summary>What was asked of the page, in order.</summary>
    public IReadOnlyList<string> Calls => _calls;

    /// <summary>True once the page was closed.</summary>
    public bool IsClosed { get; private set; }

    /// <summary>Whether the surface was still in a window when the page was closed.</summary>
    public bool ClosedInWindow { get; private set; }

    /// <summary>When true, the engine takes its time to let the page go: <see cref="LetGo"/> ends it.</summary>
    public bool HoldsOn { get; set; }

    /// <summary>Made when a view asks for it, so a test without a UI thread has none.</summary>
    public Control Surface => _surface ??= MakeSurface();

    /// <summary>True, as in a real engine: every key that reaches the page is spent there. False is a page that is not ready yet.</summary>
    public bool TakesKeys { get; set; } = true;

    /// <inheritdoc />
    public void ShowIn(Decorator place)
    {
        ArgumentNullException.ThrowIfNull(place);
        place.Child = Surface;
    }

    /// <inheritdoc />
    public void Go(Uri address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (mayOpen(address))
        {
            _calls.Add("go " + address.AbsoluteUri);
        }
        else
        {
            Say(WebPageStep.Refused, address.AbsoluteUri);
        }
    }

    /// <inheritdoc />
    public Task<string?> Run(string script, CancellationToken cancellationToken) => Task.FromResult(IsClosed ? null : Answer);

    /// <inheritdoc />
    public Task<PagePicture?> Picture(PartBox marked, CancellationToken cancellationToken) => Takes ?? Task.FromResult(IsClosed ? null : Shows);

    /// <inheritdoc />
    public void Reload() => _calls.Add("reload");

    /// <inheritdoc />
    public void Back() => _calls.Add("back");

    /// <inheritdoc />
    public void Forward() => _calls.Add("forward");

    /// <inheritdoc />
    public Task Close()
    {
        IsClosed = true;
        ClosedInWindow = _surface is not null && TopLevel.GetTopLevel(_surface) is not null;
        return HoldsOn ? _gone.Task : Task.CompletedTask;
    }

    /// <summary>The engine let the page go.</summary>
    public void LetGo() => _gone.SetResult();

    /// <summary>The page wants to go somewhere: a link, a redirect, a frame or a new window.</summary>
    /// <param name="address">Where to.</param>
    /// <returns>Whether it may.</returns>
    public bool Follow(string address)
    {
        if (Asks(address))
        {
            return true;
        }

        Say(WebPageStep.Refused, address);
        return false;
    }

    /// <summary>The engine asks whether an address may open, on a thread of its own, and has said nothing yet.</summary>
    /// <param name="address">The address.</param>
    /// <returns>The answer.</returns>
    public bool Asks(string address) => mayOpen(new Uri(address));

    /// <summary>The engine reports a step.</summary>
    /// <param name="step">What happened.</param>
    /// <param name="address">The address it is about.</param>
    /// <param name="back">Whether there is a page to go back to.</param>
    /// <param name="forward">Whether there is a page to go forward to.</param>
    /// <param name="reason">The engine's words for a failure.</param>
    public void Say(WebPageStep step, string? address = null, bool back = false, bool forward = false, string? reason = null) =>
        Changed?.Invoke(this, new WebPageEventArgs(step, address is null ? null : new Uri(address)) { CanGoBack = back, CanGoForward = forward, Reason = reason });

    private Border MakeSurface()
    {
        var surface = new Border { Name = "FakeSurface", Focusable = true };
        surface.KeyDown += (_, e) => e.Handled = TakesKeys;
        return surface;
    }

    /// <summary>A whole load that went well.</summary>
    /// <param name="address">The address.</param>
    /// <param name="back">Whether there is a page to go back to.</param>
    public void Load(string address, bool back = false)
    {
        Say(WebPageStep.Started, address);
        Say(WebPageStep.Arrived, address, back);
        Say(WebPageStep.Finished, address, back);
    }
}
