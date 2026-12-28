using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>The Workshop page: the page of an app that runs on this computer, inside Sindri.</summary>
internal sealed class WorkshopPageViewModel : ObservableObject
{
    private readonly TimeProvider _clock;

    internal WorkshopPageViewModel(IWebEngine? engine, TimeProvider clock)
    {
        _clock = clock;
        Missing = engine?.Missing;
    }

    public string? Missing { get; }

    public string AddressText { get; set; } = string.Empty;

    public IWebPage? Page { get; private set; }

    public string Line { get; private set; } = string.Empty;

    public string FailedTitle { get; private set; } = string.Empty;

    public string FailedReason { get; private set; } = string.Empty;

    public bool IsLoading { get; private set; }

    public bool IsMissing { get; private set; }

    public bool IsEmpty { get; private set; }

    public bool IsFailed { get; private set; }

    public bool IsPageShown { get; private set; }

    public bool CanReload { get; private set; }

    public bool CanGoBack { get; private set; }

    public bool CanGoForward { get; private set; }

    internal void Open() => throw new NotSupportedException(_clock.LocalTimeZone.Id);

    internal void Reload() => throw new NotSupportedException();

    internal void Back() => throw new NotSupportedException();

    internal void Forward() => throw new NotSupportedException();

    internal void SetShown(bool shown) => throw new NotSupportedException(shown ? "shown" : "hidden");

    internal Task Close() => throw new NotSupportedException();
}
