namespace Aw.Sindri.Features.Scrub;

/// <summary>Which 'sindri scrub' form ran.</summary>
public enum ScrubMode
{
    /// <summary>'scrub': standard input in, the redacted text out.</summary>
    Stdin,

    /// <summary>'scrub --staged': the added lines of the staged diff are scanned; a finding is SND-SCRUB-002.</summary>
    Staged,

    /// <summary>'scrub --install-pre-commit [--repo PATH] [--bin PATH]': the pre-commit hook is written.</summary>
    InstallPreCommit,

    /// <summary>'scrub --pushed &lt;sha&gt;[:&lt;remote sha&gt;]...': the added lines of each commit a push would send are scanned; a finding is SND-SCRUB-007, a commit that can't be read SND-SCRUB-008.</summary>
    Pushed,
}
