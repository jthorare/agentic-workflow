namespace Aw.Sindri.Core.FixProofs;

/// <summary>What one run of a check says.</summary>
public enum ProofAnswer
{
    /// <summary>Every step held.</summary>
    Passed = 1,

    /// <summary>The page was there, the steps could be made, and what the check expects did not show.</summary>
    Failed = 2,

    /// <summary>The run says nothing about the fault: the app crashed, the page did not answer, or a step could not be made.</summary>
    Unknown = 3,
}
