using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Open PR records for the board tests, as Context's stored records give them.</summary>
internal static class BoardPulls
{
    public const string Repo = "jthorare/agentic-workflow";
    public const string Sha = "0123456789abcdef0123456789abcdef01234567";

    /// <summary>An open PR by 'thor', updated at <paramref name="updatedAt"/> (default: the epoch).</summary>
    public static ReviewPull Open(int number, string author = "thor", DateTimeOffset? updatedAt = null) =>
        new(Repo, number, "PR " + number.ToString(CultureInfo.InvariantCulture), author, Draft: false, KnownInstants.Epoch, updatedAt ?? KnownInstants.Epoch, Sha, RequestedReviewers: [], Reviews: [], ReviewersRead: true, Claims: [],
            Url: $"https://github.com/{Repo}/pull/" + number.ToString(CultureInfo.InvariantCulture), Mergeable: true, HeadRef: "feat/" + number.ToString(CultureInfo.InvariantCulture))
        { HeadRepo = Repo };

    public static ReviewPull Approved(this ReviewPull pull) => pull with { Reviews = [new ReviewedAt("ana", Sha, 0, "APPROVED")] };
}
