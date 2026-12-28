namespace Aw.Sindri.Core.FixProofs;

/// <summary>Which commit a run looked at.</summary>
public enum ProofSide
{
    /// <summary>The commit before the repair: the check has to fail here.</summary>
    Old = 1,

    /// <summary>The commit with the repair: the check has to pass here.</summary>
    New = 2,
}
