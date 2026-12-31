using System.Net;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Sandbox;
using Aw.Sindri.Tests.Callers;
using Microsoft.Extensions.DependencyInjection;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.LaunchedCallers;

[Trait("Lane", "integration")]
public sealed class LaunchSecretCustodyTests(LaunchedCallerHost host) : IClassFixture<LaunchedCallerHost>
{
    [Fact]
    public async Task Verifier_enforces_downgrade_and_cleans_secrets_on_exit()
    {
        var services = host.App.Services;
        var directory = services.GetRequiredService<LauncherOptions>().SecretsDirectory;
        var launch = LaunchId.From("LCH-00000000000000000000000000000abc");
        var files = services.GetRequiredService<ILaunchFiles>();
        var verifier = services.GetRequiredService<ILaunchSecretVerifier>();
        var context = services.GetRequiredService<ILaunchSandboxContext>();
        var registry = services.GetRequiredService<LaunchSecretRegistry>();
        var secret = LaunchSecrets.Mint();
        LaunchSecrets.Write(directory, launch, secret);
        registry.Put(launch, new Dictionary<string, string>(StringComparer.Ordinal) { ["AW_SINDRI_LAUNCH_SECRET"] = secret });

        Assert.Same(files, verifier);
        Assert.True(context.Matches(launch, secret));
        Assert.False(context.Matches(launch, "wrong"));
        var hash = LaunchSecrets.PathFor(directory, launch);
        var staged = LaunchSecrets.SecretPathFor(directory, launch);
        AssertOwnerOnly(hash, staged);

        var answer = await host.Http.Ask(Get("/test/launched-caller", [.. Human(host.Token.Value), (SindriHeaders.LaunchSecret, "wrong")]));
        Assert.Equal((HttpStatusCode.OK, "Session"), (answer.Status, answer.Body));

        var refused = await host.Http.Ask(Post("/sindri/sandbox/gh-read", """{"args":[]}""",
            (SindriHeaders.Caller, "session"), (SindriHeaders.Launch, launch.Value), (SindriHeaders.LaunchSecret, "wrong")));
        Assert.Equal("SND-AUTH-003", refused.Code);

        files.Retire(launch);
        Assert.False(verifier.IsOpen(launch));
        Assert.False(context.Matches(launch, secret));
        Assert.True(files.Restore(launch));
        Assert.True(verifier.IsOpen(launch));
        files.Forget(launch);
        Assert.False(context.Matches(launch, secret));
        Assert.Empty(services.GetRequiredService<ILaunchSecrets>().For(launch));
        Assert.False(File.Exists(hash));
        Assert.False(File.Exists(staged));
    }

    private static void AssertOwnerOnly(string hash, string staged)
    {
        if (!OperatingSystem.IsWindows())
        {
            const UnixFileMode owner = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            Assert.Equal(owner, File.GetUnixFileMode(hash));
            Assert.Equal(owner, File.GetUnixFileMode(staged));
        }
    }
}
