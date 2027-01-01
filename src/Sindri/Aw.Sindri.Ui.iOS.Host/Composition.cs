using Aw.RemoteLink.Core;
using Aw.RemoteLink.Features;
using Aw.RemoteLink.Infrastructure;
using Aw.Sindri.Contracts.Routes;
using Aw.Sindri.Ui.iOS.Host.Adapters;
using Aw.Sindri.Ui.Phone.Platform;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Ui.iOS.Host;

/// <summary>Makes the app's ports from the iPhone's parts.</summary>
internal static class Composition
{
    /// <summary>Makes the ports. The phone app keeps its own links, so only the link's adapters come from the container.</summary>
    /// <param name="notices">The notifications, which the app delegate tells what iOS answers.</param>
    /// <returns>The ports.</returns>
    internal static PhonePorts Ports(PhoneNotices notices)
    {
        var keychain = new KeychainLinks();
        var name = UIDevice.CurrentDevice.Name;
        var link = new ServiceCollection()
            .AddSingleton(new LinkEnvironment(new NoObserver(), TimeProvider.System, name))
            .AddRemoteLinkFeatures()
            .AddSingleton(TimeProvider.System)
            .AddRemoteLinkForwardedHttp(SindriRoutes.RemoteService, SindriRoutes.AppReady, SindriRoutes.AppPair, SindriRoutes.Ping)
            .AddRemoteLinkInfrastructure()
            .BuildServiceProvider();
        return new PhonePorts(
            new LinkPorts(link.GetRequiredService<ISshTransport>(), link.GetRequiredService<ILinkHttp>(), keychain, keychain, link.GetRequiredService<ISindriAnswers>()),
            name,
            new PhoneFile(),
            new OwnerCheck(),
            new PhoneSystem(),
            notices,
            new PhoneClipboard(),
            new GuidIds(),
            TimeProvider.System);
    }

    private sealed class NoObserver : ILinkObserver
    {
        public void Changed(ComputerId computer, LinkState state)
        {
        }
    }
}
