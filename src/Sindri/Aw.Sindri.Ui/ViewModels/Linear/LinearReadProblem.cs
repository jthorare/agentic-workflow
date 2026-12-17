namespace Aw.Sindri.Ui.ViewModels.Linear;

/// <summary>Why the Work page's last Linear list read failed (#5259): each has its own line, so a refusal never reads as a Sindri that is down.</summary>
internal enum LinearReadProblem
{
    /// <summary>The last read answered.</summary>
    None,

    /// <summary>Nothing answered (SND-UI-001, SND-UI-002): "Sindri isn't answering".</summary>
    Unreachable,

    /// <summary>Sindri answered that its projector stalled (SND-VIEW-001).</summary>
    ViewsStalled,

    /// <summary>Sindri answered that its views rebuild (SND-API-010) or are behind (SND-API-011).</summary>
    ViewsRebuilding,

    /// <summary>The running Sindri has no Linear routes (a bare 404): an older build than the app.</summary>
    Older,

    /// <summary>Any other refusal or unreadable answer: shown with its own reason and code.</summary>
    Refused,
}
