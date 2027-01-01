using Aw.Kernel.Testing;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.PhonePush;
using Aw.Sindri.Infrastructure.PhonePush;
using Aw.Sindri.Infrastructure.Registration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.PhonePush;

/// <summary>What serve and doctor really get: the sender reads the key under Sindri's home, and the doctor line is there.</summary>
[Lane(TestLane.Integration)]
public sealed class PhonePushRegistrationTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_registered_sender_reads_the_key_in_Sindris_home()
    {
        using var folder = new PushFolder();
        folder.Write(ApplePushKeys.KeyFile, "not a key");   // why: the registered sender has Apple's real servers, so no test may give it a key that can sign
        var home = Path.GetDirectoryName(folder.Folder);
        var clock = new FakeTimeProvider();
        string? ReadEnvironment(string name) =>
            string.Equals(name, "AW_SINDRI_HOME", StringComparison.Ordinal) || string.Equals(name, "AW_STATE_DIR", StringComparison.Ordinal) ? home : null;
        var secrets = SindriInfrastructureServiceCollectionExtensions.CreateSecretPointers(ReadEnvironment, clock);
        var services = new ServiceCollection()
            .AddSingleton<TimeProvider>(clock)
            .AddSindriInfrastructure(ReadEnvironment, secrets);
        await using var provider = services.BuildServiceProvider();

        var outcome = await provider.GetRequiredService<IPhonePush>().Send(new PushAddress("aaaa", PushEnvironment.Production), new PushNote(1, "tap-1"), Cancel);

        Assert.Equal((PushResult.Failed, "KeyNotUsable"), (outcome.Result, outcome.Reason));
        Assert.Contains(services, static d => d.ServiceType == typeof(IDoctorChecks) && d.ImplementationType == typeof(PushDoctorChecks));
    }
}
