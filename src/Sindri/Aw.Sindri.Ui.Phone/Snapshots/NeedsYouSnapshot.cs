namespace Aw.Sindri.Ui.Phone.Snapshots;

/// <summary>What waited for the person, in words only. No answer is in it, so none can be sent from it.</summary>
/// <param name="At">When it was read.</param>
/// <param name="Rows">The rows, in their order.</param>
#pragma warning disable MA0182 // why: only the tests use it until the tabs do, in the next commit
internal sealed record NeedsYouSnapshot(DateTimeOffset At, IReadOnlyList<KeptRow> Rows) : ISnapshot;
#pragma warning restore MA0182
