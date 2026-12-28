namespace Aw.Sindri.Ui.ViewModels.Linear;

/// <summary>Why the Work page's last Linear list read failed (#5259): a refusal never reads as a Sindri that is down.</summary>
internal enum LinearReadProblem
{
    /// <summary>The last read answered.</summary>
    None,

    /// <summary>Nothing answered (SND-UI-001, or SND-UI-002 that is not a passed deadline): "Sindri isn't answering".</summary>
    Unreachable,

    /// <summary>The running Sindri has no Linear routes (a bare 404): an older build than the app.</summary>
    Older,

    /// <summary>A refusal, an unreadable answer or a call past its deadline: shown with its reason and code.</summary>
    Refused,
}
