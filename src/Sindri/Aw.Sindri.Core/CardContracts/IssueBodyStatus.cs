namespace Aw.Sindri.Core.CardContracts;

/// <summary>What reading a GitHub issue's text came to.</summary>
public enum IssueBodyStatus
{
    /// <summary>GitHub answered with the issue.</summary>
    Read = 1,

    /// <summary>The reference names no GitHub issue.</summary>
    NoIssue,

    /// <summary>No GitHub account is connected.</summary>
    NoAccount,

    /// <summary>GitHub says there is no such issue, or the account can't see it.</summary>
    Missing,

    /// <summary>GitHub did not answer, or answered with another error.</summary>
    Unreachable,

    /// <summary>The issue's author or its last editor can't write to the repo and isn't named in the profile, or could not be checked.</summary>
    UntrustedAuthor,
}
