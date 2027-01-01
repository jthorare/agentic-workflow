using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.Intents;

/// <summary>Connected execution context passed to an intent handler by <see cref="PhoneIntentRunner"/>.</summary>
/// <param name="Saved">The resolved saved computer.</param>
/// <param name="Api">The typed Sindri API client bound to the tunnel's credential.</param>
/// <param name="Address">The local loopback address of the tunnel.</param>
/// <param name="MultipleComputers">True when the phone has more than one saved computer.</param>
/// <param name="UsedLease">True when running over a borrowed warm <see cref="ViewModels.LinkSession"/> lease.</param>
internal sealed record IntentRunContext(
    SavedComputer Saved,
    SindriApiClient Api,
    Uri Address,
    bool MultipleComputers,
    bool UsedLease);
