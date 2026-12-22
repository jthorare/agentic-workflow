using Aw.Kernel.Services;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Features;
using Aw.RemoteLink.Features.ConnectComputer;
using Aw.RemoteLink.Features.DisconnectComputer;
using Aw.RemoteLink.Features.InstallKey;
using Aw.RemoteLink.Features.PairAgain;
using Aw.RemoteLink.Features.RemoveKeyFromComputer;
using Aw.RemoteLink.Features.ResumeComputer;
using Aw.RemoteLink.Features.StartSindri;
using Aw.RemoteLink.Features.SuspendComputer;
using Aw.RemoteLink.Features.TrustComputerChange;
using Aw.RemoteLink.Features.TrustHostKey;
using Aw.RemoteLink.Testing;
using Aw.RemoteLink.Tests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.RemoteLink.Tests.Features;

public sealed class SlicesTests
{
    private static ServiceProvider Build(LinkFixture f)
    {
        var services = new ServiceCollection();
        _ = services
            .AddSingleton<ISshTransport>(f.Transport)
            .AddSingleton<ILinkHttp>(f.Http)
            .AddSingleton<ILinkSecrets>(f.Rig.Secrets)
            .AddSingleton<ILinkKeys>(f.Rig.Keys)
            .AddSingleton(new LinkEnvironment(f.Rig.Observer, f.Clock, "joi-phone"))
            .AddRemoteLinkFeatures();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Every_slice_service_resolves_from_the_registration()
    {
        await using var provider = Build(new LinkFixture());
        await using var scope = provider.CreateAsyncScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IService<ConnectComputerRequest, ConnectComputerResponse>>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IService<TrustHostKeyRequest, TrustHostKeyResponse>>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IService<TrustComputerChangeRequest, TrustComputerChangeResponse>>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IService<InstallKeyRequest, InstallKeyResponse>>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IService<StartSindriRequest, StartSindriResponse>>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IService<PairAgainRequest, PairAgainResponse>>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IService<RemoveKeyFromComputerRequest, RemoveKeyFromComputerResponse>>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IService<ResumeComputerRequest, ResumeComputerResponse>>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IService<SuspendComputerRequest, SuspendComputerResponse>>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IService<DisconnectComputerRequest, DisconnectComputerResponse>>());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_links_are_shared_between_scopes_so_a_later_call_finds_the_computer_an_earlier_one_connected()
    {
        var f = new LinkFixture();
        await f.Known();
        await using var provider = Build(f);

        await using (var first = provider.CreateAsyncScope())
        {
            var connected = await first.ServiceProvider.GetRequiredService<IService<ConnectComputerRequest, ConnectComputerResponse>>()
                .Handle(new ConnectComputerRequest(f.Rig.Typed), LinkFixture.Ct);
            Assert.Equal(LinkPhase.Connected, connected.Value.State.Phase);
        }

        await using var second = provider.CreateAsyncScope();
        var disconnected = await second.ServiceProvider.GetRequiredService<IService<DisconnectComputerRequest, DisconnectComputerResponse>>()
            .Handle(new DisconnectComputerRequest(f.Rig.Typed.Id), LinkFixture.Ct);

        Assert.Equal(LinkPhase.Idle, disconnected.Value.State.Phase);
        Assert.Equal(f.Transport.SessionsOpened, f.Transport.SessionsDisposed);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Connect_refuses_a_computer_that_fails_validation_before_any_connection()
    {
        var f = new LinkFixture();
        await using var provider = Build(f);
        await using var scope = provider.CreateAsyncScope();

        var result = await scope.ServiceProvider.GetRequiredService<IService<ConnectComputerRequest, ConnectComputerResponse>>()
            .Handle(new ConnectComputerRequest(A.Computer().WithHost("-oProxyCommand=x").Build()), LinkFixture.Ct);

        Assert.True(result.IsError);
        Assert.Equal(0, f.Transport.Opens);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_call_for_a_computer_nobody_connected_is_UnknownComputer()
    {
        var f = new LinkFixture();
        await using var provider = Build(f);
        await using var scope = provider.CreateAsyncScope();

        var result = await scope.ServiceProvider.GetRequiredService<IService<TrustHostKeyRequest, TrustHostKeyResponse>>()
            .Handle(new TrustHostKeyRequest(f.Rig.Typed.Id), LinkFixture.Ct);

        Assert.True(result.IsError);
        Assert.Equal(RemoteLinkErrors.UnknownComputer.Code, result.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_password_in_a_request_is_not_in_its_text()
    {
        var request = new InstallKeyRequest(A.Computer().Build().Id, new LinkPassword("visible-if-broken-77"));

        Assert.DoesNotContain("visible-if-broken", request.ToString(), StringComparison.Ordinal);
        await Task.CompletedTask;
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Suspend_and_resume_through_the_services_answer_at_once_that_the_link_is_being_checked()
    {
        var f = new LinkFixture();
        await f.Known();
        await using var provider = Build(f);
        await using var scope = provider.CreateAsyncScope();
        _ = await scope.ServiceProvider.GetRequiredService<IService<ConnectComputerRequest, ConnectComputerResponse>>()
            .Handle(new ConnectComputerRequest(f.Rig.Typed), LinkFixture.Ct);

        var suspended = await scope.ServiceProvider.GetRequiredService<IService<SuspendComputerRequest, SuspendComputerResponse>>()
            .Handle(new SuspendComputerRequest(f.Rig.Typed.Id), LinkFixture.Ct);
        f.Rig.Gate.PauseAt(FakeStep.HttpReached);
        var resumed = await scope.ServiceProvider.GetRequiredService<IService<ResumeComputerRequest, ResumeComputerResponse>>()
            .Handle(new ResumeComputerRequest(f.Rig.Typed.Id), LinkFixture.Ct);

        Assert.Equal(LinkPhase.CheckingLink, suspended.Value.State.Phase);
        Assert.Equal(LinkPhase.CheckingLink, resumed.Value.State.Phase);
        _ = await scope.ServiceProvider.GetRequiredService<IService<DisconnectComputerRequest, DisconnectComputerResponse>>()
            .Handle(new DisconnectComputerRequest(f.Rig.Typed.Id), LinkFixture.Ct);
    }
}
