namespace Aw.Sindri.Core.Views;

/// <summary>A row and the <see cref="ProjectorState"/> read together from one consistent view snapshot.</summary>
/// <typeparam name="TRow">The row record.</typeparam>
/// <param name="Row">The row under the requested key, or null.</param>
/// <param name="State">The projector state from the same snapshot, or null when the views store has not been created yet.</param>
public sealed record ViewRowSnapshot<TRow>(TRow? Row, ProjectorState? State)
    where TRow : class;
