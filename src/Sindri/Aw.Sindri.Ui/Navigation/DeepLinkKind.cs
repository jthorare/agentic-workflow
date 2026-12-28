namespace Aw.Sindri.Ui.Navigation;

/// <summary>What a deep link opens (UI spec §3.3 "Deep links inside the app").</summary>
internal enum DeepLinkKind
{
    /// <summary>'home/needs-you': Home with its Needs you panel expanded.</summary>
    HomeNeedsYou,

    /// <summary>'needs-you/&lt;rowId&gt;': a needs-you row's detail.</summary>
    NeedsYou,

    /// <summary>'item/&lt;ItemId&gt;': an item's detail.</summary>
    Item,

    /// <summary>'decision/&lt;DecisionId&gt;': a decision's detail.</summary>
    Decision,

    /// <summary>'service/&lt;name&gt;': a service's detail.</summary>
    Service,

    /// <summary>'job/&lt;JobId&gt;': a job's detail.</summary>
    Job,

    /// <summary>'node/&lt;key&gt;': a context node (screens spec §4.4).</summary>
    Node,

    /// <summary>'context?item=&lt;ItemId&gt;': the Context page for an item, at its frozen scope (context spec §9 item 1).</summary>
    ContextItem,

    /// <summary>'session/&lt;provider&gt;/&lt;id&gt;': a live agent session's sheet (screens spec §4.5).</summary>
    Session,

    /// <summary>'system/&lt;dependency&gt;': a dependency's doctor check (screens spec §4.6).</summary>
    System,

    /// <summary>'setup': Settings, scrolled to the setup checklist (setup spec §5).</summary>
    Setup,

    /// <summary>'projects': the Projects page.</summary>
    Projects,

    /// <summary>'reviews': the Reviews tab (review page spec §3).</summary>
    Reviews,

    /// <summary>'project/&lt;escaped id&gt;': a project card's sheet (projects page spec §3.2); the id is url-escaped as one segment, since a led project's key holds a slash.</summary>
    Project,

    /// <summary>'projects/add': the Add project sheet over the Projects page (projects page spec §3.2); it has no subject.</summary>
    ProjectAdd,

    /// <summary>'context/page': the page sheet (Name this page, Edit page, New page) opened from the Context page's Pages and actions.</summary>
    PageSheet,

    /// <summary>'context/pages/add': the Add several pages sheet opened from the Context page's Pages and actions.</summary>
    AddSeveralPages,
    /// <summary>'context/pin': the Pin sheet (Pin this, Edit pin, New pin) opened from the Context page's concept layer; it has no subject.</summary>
    PinSheet,

    /// <summary>'reviews/library': the library errors sheet opened from the Reviews header; it has no subject.</summary>
    LibrarySheet,

    /// <summary>'reviews/&lt;owner&gt;/&lt;repo&gt;/&lt;number&gt;': one PR's review page over the Reviews tab (review page spec §6.2); the subject is "owner/repo/number".</summary>
    Review,

    /// <summary>'reviews/fix': the fix-task sheet over the review page (review page spec §8.2); it has no subject, the page's request carries the finding.</summary>
    FixTaskSheet,

    /// <summary>'connection/&lt;name&gt;': a connection's sheet over the Connections page (PR 18a), such as 'connection/linear:work'.</summary>
    Connection,

    /// <summary>'memory/&lt;name&gt;': the Memory page, on one store (PR 18a); a page link, so it opens no sheet.</summary>
    Memory,

    /// <summary>'linear/&lt;KEY&gt;': a Linear issue's read-only sheet (Linear hub spec §3), such as 'linear/ENG-12'; the same text as the sindri://linear/ENG-12 link.</summary>
    Issue,

    /// <summary>'workflow-run/&lt;slug&gt;@&lt;revision&gt;:&lt;n&gt;': one workflow run's page on the Workflows tab (#5368), such as 'workflow-run/nightly@3:12'; a page link, so it opens no sheet.</summary>
    WorkflowRun,

    /// <summary>'card/&lt;board&gt;/&lt;card&gt;': a card on its board with its terminal, what a waiting banner's click opens; a page link, so it opens no sheet.</summary>
    Card,

    /// <summary>'board/add-card': Work on the board with an add box open, the menu bar's "Add card" (issue 6105); a page link, so it opens no sheet.</summary>
    BoardAddCard,
}
