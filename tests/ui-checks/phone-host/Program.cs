using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Styling;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Features;
using Aw.RemoteLink.Infrastructure;
using Aw.Sindri.Contracts.Routes;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Views;
using Aw.UiDriver.Avalonia;
using Microsoft.Extensions.DependencyInjection;
using PhoneHost.Testing;

// PHONE_HOST_LOG: a file that gets one line per thing the iPhone itself would have done (owner check, copy).
var log = Environment.GetEnvironmentVariable("PHONE_HOST_LOG") ?? throw new InvalidOperationException("PHONE_HOST_LOG is not set");
void Say(string line)
{
    lock (log)
    {
        File.AppendAllText(log, line + "\n");
    }
}

var memory = new Memory(Say);
var link = new ServiceCollection()
    .AddSingleton(new LinkEnvironment(new Observer(Say), TimeProvider.System, "e2e-phone"))
    .AddRemoteLinkFeatures()
    .AddSingleton(TimeProvider.System)
    .AddRemoteLinkForwardedHttp(SindriRoutes.RemoteService, SindriRoutes.AppReady, SindriRoutes.AppPair, SindriRoutes.Ping)
    .AddRemoteLinkInfrastructure()
    .BuildServiceProvider();
var ports = new PhonePorts(
    new LinkPorts(link.GetRequiredService<ISshTransport>(), link.GetRequiredService<ILinkHttp>(), memory, memory, link.GetRequiredService<ISindriAnswers>()),
    "e2e-phone",
    memory,
    memory,
    memory,
    new NoNotices(Say),
    memory,
    memory,
    TimeProvider.System);

// Avalonia marks the one-view lifetime as not for apps to implement; a proxy built at run time is the way to start the phone app on a desktop.
var lifetime = DispatchProxy.Create<ISingleViewApplicationLifetime, PhoneLifetime>();
var builder = AppBuilder.Configure(() => new PhoneApp(ports)).UsePlatformDetect().WithInterFont().UseAwUiDriver([]);
builder.SetupWithLifetime(lifetime);
var window = new Window
{
    Width = 390,
    Height = 844,
    CanResize = false,
    Title = "phone",
    Content = lifetime.MainView,
    Background = new SolidColorBrush(Color.Parse("#08090a")),
    RequestedThemeVariant = ThemeVariant.Dark,
};
builder.Instance!.Run(window);
