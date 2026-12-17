using Aw.Kernel;
using Aw.Sindri.Core.Digests;

namespace Aw.Sindri.Core.Profile;

/// <summary>The checks of the 'digest:' block (issue 5255): the times read, and each quiet entry names one notify node of one workflow. They run while the digest is off too, so turning it on never meets an old typo.</summary>
internal static class DigestRules
{
    internal static Error? Check(DigestSettings? digest)
    {
        if (digest is null)
        {
            return null;
        }

        // why: an absent timezone is the machine's, which is read when the digest runs; UTC stands in for it here
        var schedule = DigestSchedule.From(digest.Timezone, digest.At, digest.QuietHours, "UTC");
        if (schedule.IsError)
        {
            return schedule.Error;
        }

        for (var i = 0; i < (digest.Quiet?.Count ?? 0); i++)
        {
            if (!QuietNotices.IsEntry(digest.Quiet![i]))
            {
                return SindriErrors.ProfileInvalid.With(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"digest.quiet[{i}]: '{digest.Quiet[i]}' is not '<workflow>/<notify node>', such as nightly/notify"));
            }
        }

        return null;
    }
}
