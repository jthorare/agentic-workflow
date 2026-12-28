using System.Text.Json;
using Aw.Context.Core;
using Aw.Context.Core.Linear;
using Aw.Context.Testing.Engine;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.LinearIssues;

/// <summary>The Linear source's facts, which the list and the triage queue start from, follow 'context.sessions.enabled'.</summary>
[Lane(TestLane.Unit)]
public sealed class LinearIssueFactsSessionTests
{
    private readonly SliceHarness _slice = new();
    private readonly InMemoryProfiles _profiles = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task With_sessions_off_a_session_reads_no_linear_source()
    {
        using var section = JsonDocument.Parse("""{"sessions":{"enabled":false}}""");
        var profile = new SindriProfile(1, "thor", Repos: [new RepoEntry("web", "/work/web")], Context: section.RootElement.Clone());
        _profiles.Live = new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml");
        _ = await _profiles.Save(_profiles.Live.Value, Token);
        using var entered = _slice.Callers.Enter(A.Caller().InRepo("web").Build());
        var engine = FakeContextEngine.WithLookups(static (_, _) => Results.Success<LinearTeamLookups?>(value: null));

        var source = await new ContextLinearIssueFacts(new LinearScopes(_profiles, _slice.Callers), engine).Source(Token);

        Assert.True(source.IsError);
        Assert.Equal(ContextErrors.SessionsDisabled.Code, source.Error.Code);
    }
}
