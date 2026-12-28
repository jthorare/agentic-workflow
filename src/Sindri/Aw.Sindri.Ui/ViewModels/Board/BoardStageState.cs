namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Visual state of one step in <see cref="BoardLifecycleStage"/>.</summary>
internal enum BoardStageState
{
    Pending,
    Open,
    Active,
    Waiting,
    Failed,
    Done,
    Merged,
    Unknown,
}
