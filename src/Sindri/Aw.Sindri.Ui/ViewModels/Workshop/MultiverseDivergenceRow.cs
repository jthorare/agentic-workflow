namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>UI projection of a candidate branch world's divergence relative to the Master Driver.</summary>
/// <param name="WorldId">Candidate world identifier.</param>
/// <param name="Branch">Candidate git branch name.</param>
/// <param name="Diverged">True when this branch diverged from Master.</param>
/// <param name="Headline">Concise highlight (for example 2 orders vs 1 order).</param>
/// <param name="TimingDeltaMs">Candidate duration minus Master duration in milliseconds.</param>
#pragma warning disable MA0182 // why: used by MultiverseViewModel (wired by the stage shell PR)
internal sealed record MultiverseDivergenceRow(
    string WorldId,
    string Branch,
    bool Diverged,
    string Headline,
    double TimingDeltaMs = 0.0);
#pragma warning restore MA0182
