namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): the Workshop (issue 7046).</summary>
internal static partial class Labels
{
    /// <summary>The page's name (it is not a tab: the palette and System's link open it).</summary>
    public const string WorkshopPage = "Workshop";

    /// <summary>System's link to the Workshop.</summary>
    internal const string WorkshopLink = "Workshop";

    /// <summary>The link's accessible name: its visible words first.</summary>
    internal const string WorkshopLinkName = "Workshop, opens the Workshop page";

    /// <summary>The address field's name.</summary>
    public const string WorkshopAddress = "Address of an app on this computer";

    /// <summary>The address field while empty.</summary>
    public const string WorkshopAddressHint = "localhost:5173";

    /// <summary>Goes to the typed address.</summary>
    public const string WorkshopOpen = "Open";

    /// <summary>One page back.</summary>
    public const string WorkshopBack = "Back";

    /// <summary>One page forward.</summary>
    public const string WorkshopForward = "Forward";

    /// <summary>Loads the page again.</summary>
    public const string WorkshopReload = "Reload";

    /// <summary>Loads a page that failed again.</summary>
    public const string WorkshopTryAgain = "Try again";

    /// <summary>The web page's name for a screen reader.</summary>
    public const string WorkshopSurface = "The app's page";

    /// <summary>The page before an address.</summary>
    public const string WorkshopEmptyTitle = "Show an app that runs on this computer";

    /// <summary>What to do on the empty page.</summary>
    public const string WorkshopEmptyText = "Start the app, then type its address above. A port alone is enough.";

    /// <summary>The page without a web engine.</summary>
    public const string WorkshopMissingTitle = "A part is missing on this computer";

    /// <summary>A head that has no web engine at all.</summary>
    internal const string WorkshopNoEngine = "This build of Sindri can't show web pages.";

    /// <summary>A typed text that is no address.</summary>
    internal const string WorkshopNoAddress = "Type an address, such as localhost:5173.";

    /// <summary>The address of the running Sindri, typed or wanted by a page.</summary>
    internal const string WorkshopOwn = "That address is Sindri itself. The Workshop shows other apps.";

    /// <summary>An address asked for before the app is connected to Sindri.</summary>
    internal const string WorkshopConnecting = "Sindri is still connecting. Open the address again in a moment.";

    /// <summary>A page that wants to go to an address that is none.</summary>
    internal const string WorkshopUnreadable = "The page wanted to open an address that Sindri can't read.";

    /// <summary>A page that calls alert, confirm or prompt.</summary>
    internal const string WorkshopBox = "The page wanted to show a message box. The Workshop doesn't show those, so the page got the answer Cancel.";

    /// <summary>A page whose process ended.</summary>
    internal const string WorkshopCrashedTitle = "The page stopped";

    /// <summary>X-Ray toolbar button and overlay title (row 122).</summary>
    public const string WorkshopXray = "X-Ray";

    /// <summary>X-Ray toolbar button tooltip and accessible hint.</summary>
    public const string WorkshopXrayHint = "Hold Option (Alt) or toggle X-Ray to inspect live HTTP, handler, and SQL traces";

    /// <summary>Refreshes X-Ray traces.</summary>
    public const string WorkshopXrayRefresh = "Refresh";

    /// <summary>Closes the pinned X-Ray overlay.</summary>
    public const string WorkshopXrayClose = "Close";

    /// <summary>Empty state when Sindri is offline or unreachable.</summary>
    internal const string WorkshopXrayOffline = "Sindri is offline — connect to inspect X-Ray traces";

    /// <summary>Empty state when no Workshop run is active.</summary>
    internal const string WorkshopXrayNoRun = "Start a Workshop run to inspect X-Ray traces";

    /// <summary>Empty state when a run is active but has emitted no spans yet.</summary>
    internal const string WorkshopXrayNoTraces = "No traces yet — waiting for OTLP spans on loopback";

    /// <summary>What to do about a page whose process ended.</summary>
    internal const string WorkshopCrashedText = "Its process ended. Try again to load it.";

    private const string WorkshopNext = "Start the app, then try again.";

    /// <summary>A typed address of another computer.</summary>
    /// <param name="address">The address.</param>
    /// <returns>The sentence.</returns>
    internal static string WorkshopElsewhere(Uri address) =>
        (NamesSite(address) ? address.Host : $"A {address.Scheme}: address") + " is not on this computer. Only localhost, 127.0.0.1 and [::1] open here.";

    /// <summary>A link, a redirect or a frame that leads to another computer.</summary>
    /// <param name="address">The address.</param>
    /// <returns>The sentence.</returns>
    internal static string WorkshopRefused(Uri address) =>
        (NamesSite(address) ? $"The page wanted to go to {address.Host}." : $"The page wanted to open a {address.Scheme}: link.") + " Only addresses on this computer open here.";

    /// <summary>A page on its way.</summary>
    /// <param name="address">The address in words.</param>
    /// <returns>The words.</returns>
    internal static string WorkshopOpening(string address) => $"Opening {address}…";

    /// <summary>An app that took the call and says nothing.</summary>
    /// <param name="address">The address in words.</param>
    /// <returns>The sentence.</returns>
    internal static string WorkshopSlow(string address) => $"{address} hasn't answered for 10 seconds. Still waiting.";

    /// <summary>An app that can't be reached.</summary>
    /// <param name="address">The address in words.</param>
    /// <returns>The title.</returns>
    internal static string WorkshopFailedTitle(string address) => $"{address} doesn't answer";

    /// <summary>Why the app can't be reached, and what to do.</summary>
    /// <param name="reason">The engine's words, or null.</param>
    /// <returns>The sentences.</returns>
    internal static string WorkshopFailedText(string? reason) => string.IsNullOrWhiteSpace(reason) ? WorkshopNext : $"{reason.Trim().TrimEnd('.')}. {WorkshopNext}";

    // the commands that start a repo's app (issue 7047)
    private static Dictionary<string, string> WorkshopActions() => new(StringComparer.Ordinal)
    {
        ["ApproveWorkshop"] = "Approve how the app starts",
        ["StartWorkshop"] = "Start the app of a worktree",
        ["StopWorkshop"] = "Stop the app of a worktree",
        ["WriteWorkshopDraft"] = "Write the drafted workshop file",
    };

    // A mailto: link has a host too, but it names no site.
    private static bool NamesSite(Uri address) => address.Host.Length > 0 && address.AbsoluteUri.Contains("://", StringComparison.Ordinal);

    /// <summary>The button that opens the app a second time beside the first (parity row 124).</summary>
    public const string WorkshopTwo = "Two sign-ins";

    /// <summary>What the button does.</summary>
    public const string WorkshopTwoHint = "Show the app twice, side by side. Each side signs in on its own.";

    /// <summary>The left page while two show.</summary>
    public const string WorkshopSignInA = "Sign-in A";

    /// <summary>The right page while two show.</summary>
    public const string WorkshopSignInB = "Sign-in B";

    internal const string WorkshopSecondStopped = "The page of sign-in B stopped. Choose Two sign-ins to open it again.";

    internal static string WorkshopSecondFailed(string? reason) => "Sign-in B couldn't load the page" + (string.IsNullOrWhiteSpace(reason) ? "." : $": {reason}");
}
