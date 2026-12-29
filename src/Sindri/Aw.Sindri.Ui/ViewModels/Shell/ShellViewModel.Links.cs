using Aw.Sindri.Ui.Navigation;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>Deep links (UI spec §3.3, screens spec §3): where a link goes.</summary>
internal sealed partial class ShellViewModel
{
    /// <summary>Goes where a deep link points: a page, or the detail sheet with its subject.</summary>
    /// <param name="link">The link.</param>
    internal void Navigate(DeepLink link)
    {
        if (!AskBeforeLeavingFor(link, rowSheet: false))
        {
            Navigate(link, rowSheet: false);
        }
    }

    /// <summary>
    /// Goes where a deep link points, opening a Needs-you row's own sheet over the page instead of the inbox: what the strip's
    /// Answer does, which keeps its row as the opener the sheet's Esc returns to.
    /// </summary>
    /// <param name="link">The link.</param>
    internal void NavigateToRowSheet(DeepLink link)
    {
        if (!AskBeforeLeavingFor(link, rowSheet: true))
        {
            Navigate(link, rowSheet: true);
        }
    }

    private void Navigate(DeepLink link, bool rowSheet)
    {
        if (OpenPageOnly(link))
        {
            return;
        }

        if (link.Kind == DeepLinkKind.HomeNeedsYou || link.Subject is null)
        {
            GoTo(PageId.Home);
            return;
        }

        link = Canonical(link);
        if (link.Kind == DeepLinkKind.NeedsYou && !rowSheet)
        {
            OpenNeedsYou(link.Subject);
            return;
        }

        if (OpenWholePage(link))
        {
            return;
        }

        if (PageOf(link.Kind) is { } page)
        {
            GoTo(page);
        }

        if (OpenSheet(link) && link.Kind is DeepLinkKind.NeedsYou or DeepLinkKind.Decision)
        {
            SelectRowOf(link);
        }
    }

    // The tray and a needs-you link take a nested park to its child, as a click on its row does; a decision row is the decision's own link, so it never gets here.
    private void OpenNeedsYou(string? subject)
    {
        if (!OpenTargetOf(subject))
        {
            OpenNeedsYouInbox(subject);
        }
    }

    // The links that need no subject: a page (see PageOnly), or the Add project sheet over the Projects page.
    private bool OpenPageOnly(DeepLink link)
    {
        if (link.Kind == DeepLinkKind.ProjectAdd)
        {
            GoTo(PageId.Projects);
            _ = OpenSheet(link);
            return true;
        }

        if (link.Kind == DeepLinkKind.Setup)
        {
            return OpenSetup();
        }

        if (link.Kind == DeepLinkKind.BoardAddCard)
        {
            OpenBoardAddCard();
            return true;
        }

        if (PageOnly(link.Kind) is not { } only)
        {
            return false;
        }

        GoTo(only);
        return true;
    }

    // The links that name a page and nothing else.
    private static PageId? PageOnly(DeepLinkKind kind) =>
        kind == DeepLinkKind.Projects ? PageId.Projects : kind == DeepLinkKind.Reviews ? PageId.Reviews : null;

    // The links that open a whole page of their own, with no sheet: the Context page for an item (its frozen scope is read as it opens).
    private bool OpenWholePage(DeepLink link)
    {
        if (link.Kind == DeepLinkKind.ContextItem)
        {
            GoTo(PageId.Context);
            _ = Context.OpenForItem(link.Subject!, CancellationToken.None);   // why: a link of this kind always has a subject
            return true;
        }

        if (link.Kind == DeepLinkKind.Memory)
        {
            OpenMemoryStore(link.Subject!);   // why: a link of this kind always has a subject
            return true;
        }

        if (link.Kind == DeepLinkKind.WorkflowRun)
        {
            OpenWorkflowRun(link.Subject!);   // why: a link of this kind always has a subject
            return true;
        }

        if (link.Kind == DeepLinkKind.Card && link.Subject?.Split('/') is [var board, var card])
        {
            OpenLinkedCard(board, card);
            return true;
        }

        if (link.Kind == DeepLinkKind.Review && link.Subject?.Split('/') is [var owner, var repo, var number])
        {
            OpenReviewPage(owner + "/" + repo, int.Parse(number, System.Globalization.CultureInfo.InvariantCulture));
            return true;
        }

        return false;
    }

    // One rule for a row's link (the tray, a deep link, a click): a needs-you link whose row is a decision is the decision's own link.
    private DeepLink Canonical(DeepLink link) =>
        link.Kind == DeepLinkKind.NeedsYou && link.Subject is { } rowId
        && NeedsYou.Row(rowId) is { Entry.DecisionId: { } decisionId }
            ? new DeepLink(DeepLinkKind.Decision, decisionId)
            : link;

    // The rev 8 links name a page (screens spec §3); the older ones open their sheet over the page shown.
    private static PageId? PageOf(DeepLinkKind kind) => kind switch
    {
        DeepLinkKind.Node => PageId.Context,
        DeepLinkKind.Session => PageId.Agents,
        DeepLinkKind.System => PageId.System,
        DeepLinkKind.Project or DeepLinkKind.ProjectAdd => PageId.Projects,
        DeepLinkKind.Review or DeepLinkKind.FixTaskSheet => PageId.Reviews,
        DeepLinkKind.Connection => PageId.Connections,   // a connection's sheet opens over its page
        DeepLinkKind.Job => PageId.Jobs,   // System's "View job" and the tray open the page with that job's sheet
        DeepLinkKind.HomeNeedsYou or DeepLinkKind.NeedsYou or DeepLinkKind.ContextItem or DeepLinkKind.Item or DeepLinkKind.Decision or DeepLinkKind.Service or DeepLinkKind.Setup or DeepLinkKind.Projects or DeepLinkKind.Reviews or DeepLinkKind.LibrarySheet or DeepLinkKind.PageSheet or DeepLinkKind.AddSeveralPages or DeepLinkKind.PinSheet or DeepLinkKind.Issue or DeepLinkKind.Memory or DeepLinkKind.WorkflowRun or DeepLinkKind.Card or DeepLinkKind.BoardAddCard => null,
        _ => null,
    };
}
