namespace Aw.Sindri.Host.Listeners;

/// <summary>
/// The one way production code makes a web host's builder: serve's own server and every extra listener start here
/// (issue 7149; BannedSymbols.All.txt refuses the others). It sits in its own namespace so that every part of the host can use it.
/// </summary>
internal static class LoopbackBuilder
{
    /// <summary>The builder argument that keeps ASP.NET from watching the content root for appsettings changes.</summary>
    internal const string NoConfigReload = "--hostBuilder:reloadConfigOnChange=false";

    /// <summary>A builder that reads no file, no environment variable and no argument, and watches no folder.</summary>
    /// <returns>The builder; its caller adds the listener.</returns>
    internal static WebApplicationBuilder Create()
    {
        // The environment is pinned too: an inherited ASPNETCORE_ENVIRONMENT/DOTNET_ENVIRONMENT=Development would make
        // the request binding throw instead of answering 400, turning bad input into a 500. The content root is the build
        // folder, never the working directory: the builder's appsettings reload watcher walks and watches every folder
        // under its root, so serve started in ~ never got to control.json (#2930). The host reads no file from it.
        // The one argument turns that watcher off: each one is an inotify instance, a user gets 128, and a test run
        // starts hundreds of hosts (#3459). Sources.Clear() below drops the argument again with every other source.
#pragma warning disable RS0030 // this is the shared helper the ban points to: it sets the content root and turns the reload watcher off
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
        {
            Args = [NoConfigReload],
            EnvironmentName = Environments.Production,
            ContentRootPath = AppContext.BaseDirectory,
        });
#pragma warning restore RS0030
        builder.Configuration.Sources.Clear();   // drops the ASPNETCORE_/DOTNET_ environment and command-line sources
        _ = builder.Configuration.AddInMemoryCollection();   // the host still writes its own settings somewhere
        _ = builder.WebHost.PreferHostingUrls(preferHostingUrls: false);
        return builder;
    }
}
