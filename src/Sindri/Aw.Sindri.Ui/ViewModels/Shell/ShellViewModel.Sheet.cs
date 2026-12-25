using System.ComponentModel;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.ViewModels.NeedsYou;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>The detail sheet and its subject (UI spec §3.3, §4.2): open, closed to the edge tab, reopened. <see cref="Navigate(DeepLink)"/> opens it.</summary>
internal sealed partial class ShellViewModel
{
    /// <summary>True while the detail sheet is open on the page shown: a sheet belongs to the page it opened on, and waits there while another shows.</summary>
    public bool IsSheetOpen => _sheetOpened && _sheetPage == CurrentPage;

    // Opened and not closed since, and the page it belongs to (issues 2792, 3086).
    private bool _sheetOpened;
    private PageId _sheetPage;

    /// <summary>The sheet's subject (the deep link's subject); kept after the sheet closes for the edge tab; empty before the first.</summary>
    public string SheetSubject => SheetLink?.Subject ?? string.Empty;

    /// <summary>The sheet's visible title: the subject's name once drawn (an agent's heading), else the subject itself; the ref stays in the tooltip.</summary>
    public string SheetTitle => NamedSubject;

    private void OnDecisionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(DecisionSheetViewModel.Heading), StringComparison.Ordinal))
        {
            Changed(nameof(SheetTitle), nameof(SheetName), nameof(EdgeTabName));
        }
    }

    /// <summary>The link the sheet was opened by (its kind and subject); null before the first.</summary>
    public DeepLink? SheetLink { get; private set; }

    /// <summary>True when the closed sheet shows its edge tab (a subject was opened before).</summary>
    public bool HasEdgeTab => SheetSubject.Length > 0;

    /// <summary>The sheet shows when it's open over a visible page.</summary>
    public bool IsSheetShown => IsSheetOpen && IsConnected;

    /// <summary>The sheet's accessible name: the kind's noun and the subject ("Session X"); an id that names itself stays bare.</summary>
    public string SheetName => SheetLink is { } link && Labels.KindNoun(link.Kind) is { Length: > 0 } noun ? noun + " " + NamedSubject : SheetLink?.Kind == DeepLinkKind.ProjectAdd ? Labels.ProjectAddHeading : SheetLink?.Kind is DeepLinkKind.PinSheet or DeepLinkKind.PageSheet or DeepLinkKind.AddSeveralPages or DeepLinkKind.LibrarySheet ? NamedSubject : SheetSubject;

    /// <summary>The edge tab's accessible name: "Reopen" and the sheet's name, its kind's noun in lower case; an item reads its title, or the bare noun while it loads, never the raw address.</summary>
    public string EdgeTabName => Labels.Reopen + " " + EdgeTabSubject;

#pragma warning disable IDE0072 // every other kind falls to the noun arm
    private string EdgeTabSubject => SheetLink?.Kind switch
    {
        DeepLinkKind.Item => Joined("item", Item.Title),
        { } kind when Labels.KindNoun(kind) is { Length: > 0 } noun => char.ToLowerInvariant(noun[0]) + noun[1..] + " " + NamedSubject,
        _ => SheetSubject,
    };
#pragma warning restore IDE0072

    private static string Joined(string noun, string title) => title.Length > 0 ? noun + " " + title : noun;

    /// <summary>The edge tab's text: the item's readable title once read, else the sheet kind's plain word; never a raw address.</summary>
#pragma warning disable IDE0072 // the kinds whose subject is already a readable name keep it
    public string EdgeTabText => SheetLink?.Kind switch
    {
        DeepLinkKind.Item => Item.Title.Length > 0 ? Item.Title : Labels.EdgeTabItem,
        DeepLinkKind.NeedsYou => Labels.EdgeTabNeedsYou,
        DeepLinkKind.Decision => Labels.EdgeTabDecision,
        DeepLinkKind.Job => Labels.EdgeTabJob,
        DeepLinkKind.Connection => Labels.EdgeTabConnection,
        DeepLinkKind.Project => ProjectSheet.Heading.Length > 0 ? ProjectSheet.Heading : Labels.EdgeTabProject,
        DeepLinkKind.Session => Labels.EdgeTabSession,
        DeepLinkKind.PageSheet or DeepLinkKind.AddSeveralPages => NamedSubject,
        _ => SheetSubject,
    };
#pragma warning restore IDE0072

    /// <summary>The edge tab shows when the sheet is closed and has a subject, over a visible page, on the page it was closed on.</summary>
    public bool IsEdgeTabShown => !_sheetOpened && HasEdgeTab && !IsSessionSheet && IsConnected && _sheetPage == CurrentPage;

    /// <summary>True while the sheet shows its "not served yet" placeholder: until a lane's content claims the link's kind.</summary>
#pragma warning disable IDE0072 // the lanes populate the kinds they claim; every other kind keeps the placeholder
    public bool IsSheetPlaceholderShown => SheetLink?.Kind switch
    {
        DeepLinkKind.Item => false,
        DeepLinkKind.NeedsYou or DeepLinkKind.Decision => false,
        // LANE ANCHOR U3': one `DeepLinkKind.X or … => false` arm claims the kinds from the placeholder (kinds: NeedsYou, Decision), as screens spec §8 assigns them. `Item` is U2's item sheet (#197): its arm, `DeepLinkKind.Item => false`, is written above both markers. `HomeNeedsYou` is a page link, not a sheet. Insert immediately above this marker, never between the markers.
        // LANE ANCHOR U9: one `DeepLinkKind.X or … => false` arm claims the kinds (kinds: Node), the node card of the Context page (U9b writes the arm; until then Node still shows the placeholder). System, Service and Job are claimed later, at this switch, by the phase that renders them (screens spec §8). Insert immediately below this marker, never between the markers.
        // LANE ANCHOR U11a: one `DeepLinkKind.X or … => false` arm claims the kinds (kinds: Session), U11a's session sheet (collector spec CU-3); the arm is written by the sheet's builder (T4), not by the contract. Insert immediately below this marker, never between the markers.
        DeepLinkKind.Session => false,
        DeepLinkKind.Job => false,
        DeepLinkKind.Connection => false,
        DeepLinkKind.Project => false,
        DeepLinkKind.ProjectAdd => false,
        DeepLinkKind.PageSheet => false,
        DeepLinkKind.AddSeveralPages => false,
        DeepLinkKind.PinSheet => false,
        DeepLinkKind.LibrarySheet => false,
        DeepLinkKind.FixTaskSheet => false,
        DeepLinkKind.Issue => false,
        _ => true,
    };
#pragma warning restore IDE0072

    /// <summary>Opens the sheet on a deep link's subject, keeping the link's kind (an item and a workflow with one subject are two sheets).</summary>
    /// <param name="link">The link, with a subject.</param>
    /// <returns>False when the sheet there holds typed text and stays.</returns>
    internal bool OpenSheet(DeepLink link)
    {
        var itsOwn = link.Subject is not null && link == SheetLink;   // the same subject again replaces nothing
        if (!itsOwn && KeepsTypedSheet())
        {
            return false;
        }

        SheetLink = link;
        (_sheetOpened, _sheetPage) = (true, CurrentPage);
        ForgetRowSheetUnless(link);
        OnSheetOpened(link);
        Changed(nameof(IsItemSheet), nameof(IsNeedsYouSheet), nameof(IsDecisionSheet), nameof(SheetLink), nameof(SheetSubject), nameof(SheetTitle), nameof(SheetTitleIsMono), nameof(SheetName), nameof(EdgeTabName), nameof(EdgeTabText), nameof(IsSheetOpen), nameof(HasEdgeTab), nameof(IsSheetShown), nameof(IsEdgeTabShown), nameof(IsSheetPlaceholderShown));
        return true;
    }

    /// <summary>Closes the sheet (Esc); its subject stays on the edge tab.</summary>
    internal void CloseSheet()
    {
        _sheetOpened = false;
        if (IsLibrarySheet)
        {
            Reviews.Library.Close();
        }

        if (IsFixTaskSheet && ReviewFix.IsOpen)
        {
            ReviewFix.Close();
        }

        if (IsConnectionSheet)
        {
            ConnectionSheet.Close();   // a sign-in's browser wait stops; reopening reads the connection again
        }

        if (IsProjectSheet)
        {
            ProjectSheet.ClearPendingAction();
        }

        _ = NeedsYou.CloseSheet();
        Changed(nameof(IsSheetOpen), nameof(IsSheetShown), nameof(IsEdgeTabShown));
    }

    /// <summary>Opens the sheet again on its last subject (the edge tab).</summary>
    internal void ReopenSheet()
    {
        if (!HasEdgeTab)
        {
            return;
        }

        (_sheetOpened, _sheetPage, OpenerRow, OpenerSession) = (true, CurrentPage, null, null);
        RefreshSheet();
        Changed(nameof(IsSheetOpen), nameof(IsSheetShown), nameof(IsEdgeTabShown));
    }

    // A page change hides another page's sheet, and shows this page's again with what is true now.
    private void OnSheetPageChanged()
    {
        if (!_sheetOpened)
        {
            return;
        }

        Changed(nameof(IsSheetOpen), nameof(IsSheetShown));
        if (IsSheetOpen)
        {
            RefreshSheet();
        }
    }

    private void RefreshSheet()
    {
        if (Health.ApiUrl() is { } url)
        {
            _ = RefreshOpenSheet(url, CancellationToken.None);
        }
    }

    // The one read of an open sheet, followed on every event and made again on return. Nobody sees a closed sheet, or one waiting on another page, so it costs no reads.
#pragma warning disable IDE0072 // the other kinds have nothing to read again
    private Task RefreshOpenSheet(Uri url, CancellationToken cancellationToken) => !IsSheetOpen ? Task.CompletedTask : SheetLink?.Kind switch
    {
        DeepLinkKind.Item => Item.Refresh(url, cancellationToken),
        DeepLinkKind.Job => JobSheet.Refresh(url, cancellationToken),
        DeepLinkKind.Connection => ConnectionSheet.Refresh(url, cancellationToken),
        DeepLinkKind.Project => ProjectSheet.Refresh(url, cancellationToken),
        DeepLinkKind.Session => AgentSheet.Refresh(url, cancellationToken),
        DeepLinkKind.Issue => IssueSheet.Refresh(url, cancellationToken),
        _ => Task.CompletedTask,
    };
#pragma warning restore IDE0072
}
