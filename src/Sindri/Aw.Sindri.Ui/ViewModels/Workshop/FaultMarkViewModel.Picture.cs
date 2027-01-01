using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>The picture of a marked fault (<see cref="FaultMarkViewModel"/>, continued): taken with the mark, shown small and large, and left out when the person says so.</summary>
internal sealed partial class FaultMarkViewModel
{
    /// <summary>The picture of the page, or null when none shows it.</summary>
    public PagePicture? Picture
    {
        get;
        private set
        {
            Set(ref field, value);
            SendsPicture = value is not null;
            ShowsLarge = false;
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
            ShowsLarge = ShowsLarge && value;
            OnChanged(nameof(PictureText));
            OnChanged(nameof(PictureLabel));
        }
    }

    /// <summary>What is said under the picture.</summary>
    public string PictureText => SendsPicture ? Labels.FaultWithPicture : HasPicture ? Labels.FaultPictureLeftOut : Labels.FaultNoPicture;

    /// <summary>The words of the picture's button.</summary>
    public string PictureLabel => SendsPicture ? Labels.FaultLeavePicture : Labels.FaultTakePicture;

    /// <summary>True while the picture lies large over the page.</summary>
    public bool ShowsLarge
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(LargeLabel));
        }
    }

    /// <summary>The words of a press on the small picture.</summary>
    public string LargeLabel => ShowsLarge ? Labels.FaultPictureSmall : Labels.FaultPictureLarge;

    /// <summary>Shows the picture large over the page, or closes that.</summary>
    internal void ToggleLarge() => ShowsLarge = SendsPicture && !ShowsLarge;

    /// <summary>Esc: closes the large picture, else turns marking off.</summary>
    internal void Leave()
    {
        if (ShowsLarge)
        {
            ShowsLarge = false;
        }
        else
        {
            Stop();
        }
    }

    /// <summary>Leaves the picture out, or takes it along again.</summary>
    internal void TogglePicture() => SendsPicture = HasPicture && !SendsPicture;

    /// <summary>Takes the picture away for good: the form can't show it, and nobody sends what they didn't see.</summary>
    internal void DropPicture() => Picture = null;

    private async Task<PagePicture?> TakePicture(PartBox marked, CancellationToken cancellationToken) =>
        await Within(ct => page() is { } open ? open.Picture(marked, ct) : Task.FromResult<PagePicture?>(null), static () => { }, cancellationToken).ConfigureAwait(true) is { IsBlank: false } picture ? picture : null;
}
