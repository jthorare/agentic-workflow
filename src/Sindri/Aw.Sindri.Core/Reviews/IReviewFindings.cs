namespace Aw.Sindri.Core.Reviews;

/// <summary>Reads the review file the <c language="text">review</c> skill saves on this machine. It never writes it.</summary>
public interface IReviewFindings
{
    /// <summary>The saved findings of one pull request.</summary>
    /// <param name="pull">The pull request.</param>
    /// <returns>The findings, or null when there is no readable review file.</returns>
    public ReviewFindings? Read(ReviewPullRef pull);
}
