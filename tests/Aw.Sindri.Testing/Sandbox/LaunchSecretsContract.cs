using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Sandbox;
using Xunit;

namespace Aw.Sindri.Testing.Sandbox;

/// <summary>The contract every <see cref="ILaunchSecrets"/> honours: a launch gets the values it was given, and no other launch gets them.</summary>
public abstract class LaunchSecretsContract
{
    /// <summary>The secrets under test, where <paramref name="launch"/> has <paramref name="values"/> and no other launch has any.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="values">Its values by variable name.</param>
    /// <returns>The secrets.</returns>
    protected abstract ILaunchSecrets With(LaunchId launch, IReadOnlyDictionary<string, string> values);

    /// <summary>A launch reads back its own values.</summary>
    [Fact]
    public void A_launch_gets_its_own_values()
    {
        var secrets = With(A.FirstLaunchId, new Dictionary<string, string>(StringComparer.Ordinal) { ["AW_SINDRI_LAUNCH_SECRET"] = "p-1" });

        Expect.Equal("p-1", secrets.For(A.FirstLaunchId)["AW_SINDRI_LAUNCH_SECRET"]);
    }

    /// <summary>Another launch gets an empty answer, never somebody else's values.</summary>
    [Fact]
    public void Another_launch_gets_none()
    {
        var secrets = With(A.FirstLaunchId, new Dictionary<string, string>(StringComparer.Ordinal) { ["AW_SINDRI_LAUNCH_SECRET"] = "p-1" });

        Expect.Equal(0, secrets.For(LaunchId.From("LCH-" + new string('0', 32))).Count);
    }
}
