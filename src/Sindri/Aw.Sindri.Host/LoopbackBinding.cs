using System.Globalization;
using System.Net;
using System.Text.Json;
using Aw.Kernel.Telemetry;
using Aw.Sindri.Host.Mcp;
using Aw.Sindri.Host.Remote;
using Aw.Sindri.Host.Server;
using Microsoft.AspNetCore.Server.Kestrel.Core;

namespace Aw.Sindri.Host;

/// <summary>
/// Builds the web host so that the only listener is 127.0.0.1 (spec §4d runtime hardening): no command-line
/// arguments and no environment variables reach the web host's configuration, the host environment is always
/// Production (whatever ASPNETCORE_ENVIRONMENT or DOTNET_ENVIRONMENT say), PreferHostingUrls is off, and Kestrel
/// listens with Listen(IPAddress.Loopback, port) only. The port is AW_SINDRI_PORT (0 picks a free one); serve's host
/// instead adds its one loopback listener through <see cref="ServePort"/> (the variable, else the approved api.port, else
/// 7410) before it starts, and refuses to start when that didn't run (<see cref="ServeListenerCheck"/>).
/// </summary>
internal static class LoopbackBinding
{
    internal const string PortVariable = "AW_SINDRI_PORT";

    /// <summary>The builder argument that keeps ASP.NET from watching the content root for appsettings changes.</summary>
    internal const string NoConfigReload = "--hostBuilder:reloadConfigOnChange=false";

    internal static WebApplication Build(string[] args, Func<string, string?> environment, TimeProvider clock, Action<IServiceCollection>? configure = null)
    {
        if (args.Length > 0)
        {
            throw new ArgumentException("This host takes no command-line arguments: its address is fixed to loopback.", nameof(args));
        }

        var builder = CreateBuilder();
        _ = builder.WebHost.UseKestrel(kestrel => Listen(kestrel, environment));
        _ = builder.Logging.ClearProviders();   // Kernel telemetry (AddKernelTelemetry in Compose) is the only logger: scrubbed JSON lines
        _ = Composition.Compose(builder.Services, environment, clock);
        configure?.Invoke(builder.Services);
        _ = builder.Services.ConfigureHttpJsonOptions(o => CopyProfile(o.SerializerOptions));
        _ = builder.Services.AddSindriMcp();   // /sindri/mcp needs the web host's services, so only the web app registers it
        _ = builder.Services.AddProblemDetails();   // its post-configure step adds ProblemDetails' JSON context to the chain
        var app = builder.Build();
        _ = app.Services.GetRequiredService<TelemetryRuntime>();   // resolved here, so the container disposes it with the app (Program.cs and every test)
        return app;
    }

    private static void Listen(KestrelServerOptions kestrel, Func<string, string?> environment)
    {
        if (kestrel.ApplicationServices.GetService<ServePort>() is null)   // serve adds its loopback listener once it chose the port
        {
            kestrel.Listen(IPAddress.Loopback, PortFrom(environment));
        }

        // The remote port (boards PR 13): one loopback endpoint Kestrel binds and unbinds while it runs, as serve's start, 'sindri remote on' and 'off' set and clear it.
        // The source is in memory, so no file is read and nothing is watched on disk; the listeners above are code, and this never changes them.
        if (kestrel.ApplicationServices.GetService<RemoteEndpointSource>() is { } remote)
        {
            _ = kestrel.Configure(new ConfigurationBuilder().Add(remote).Build(), reloadOnChange: true)
                .Endpoint(RemoteEndpointSource.Name, endpoint => endpoint.ListenOptions.Use(next => connection => remote.Track(connection, next)));   // so 'off' can cut what is left
        }
    }

    /// <summary>The one way production code makes a web host's builder: every listener of serve starts here (issue 7149; BannedSymbols.All.txt refuses the others).</summary>
    internal static WebApplicationBuilder CreateBuilder()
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

    private static int PortFrom(Func<string, string?> environment)
        => int.TryParse(environment(PortVariable), NumberStyles.None, CultureInfo.InvariantCulture, out var port) ? port : 0;

    /// <summary>Copies the Kernel JSON profile into ASP.NET's options (AwJson's options are read-only and can't be assigned).</summary>
    private static void CopyProfile(JsonSerializerOptions target)
    {
        var profile = SindriJson.CreateOptions();
        target.TypeInfoResolverChain.Clear();   // AddProblemDetails' post-configure step adds ProblemDetails' context after this runs
        foreach (var context in SindriJson.Contexts)
        {
            target.TypeInfoResolverChain.Add(context);
        }

        target.PropertyNamingPolicy = profile.PropertyNamingPolicy;
        target.PropertyNameCaseInsensitive = profile.PropertyNameCaseInsensitive;   // the Web defaults are case-insensitive
        target.NumberHandling = profile.NumberHandling;                             // and read numbers from strings
        target.DefaultIgnoreCondition = profile.DefaultIgnoreCondition;
        target.UnmappedMemberHandling = profile.UnmappedMemberHandling;
        target.Encoder = profile.Encoder;
        target.RespectNullableAnnotations = profile.RespectNullableAnnotations;
        target.RespectRequiredConstructorParameters = profile.RespectRequiredConstructorParameters;
        foreach (var converter in profile.Converters)
        {
            target.Converters.Add(converter);
        }
    }
}
