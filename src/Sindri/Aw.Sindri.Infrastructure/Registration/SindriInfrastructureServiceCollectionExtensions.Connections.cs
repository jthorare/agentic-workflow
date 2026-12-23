using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Connections.OAuth;
using Aw.Sindri.Core.Connections.Polling;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Templates;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Secrets;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Infrastructure.Connections;
using Aw.Sindri.Infrastructure.Connections.Polling;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Workflow;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Infrastructure.Registration;

public static partial class SindriInfrastructureServiceCollectionExtensions
{
    // Connections (PR 10a): the store, the keychain secrets, the presets, the loopback sign-in and the token client.
    private static IServiceCollection AddConnections(this IServiceCollection services)
        => services
            .AddSingleton<IConnectionStore, SqliteConnectionStore>()
            .AddSingleton<ICiSourceLookup, GitHubCiSourceLookup>()   // #3534: the starter templates' CI step
            .AddSingleton<IConnectionSecrets>(static sp => new KeychainConnectionSecrets(sp.GetRequiredService<ISecretWriter>(), sp.GetRequiredService<ISecretPointers>(), new ProcessToolRunner()))
            .AddSingleton<IConnectionPresetCatalog, EmbeddedConnectionPresets>()
            .AddSingleton<IEnvironmentReader, ProcessEnvironmentReader>()
            .AddSingleton<IConnectionProbe>(static _ => new HttpConnectionProbe(new HttpClient()))
            .AddSingleton<IKeyCheck>(static _ => new HttpKeyCheck(NoRedirectClient()))   // #4357: a pasted key is checked with its service before it is stored
            .AddSingleton<IOAuthClient>(static sp => new HttpOAuthClient(new HttpClient(), sp.GetRequiredService<TimeProvider>())).AddSingleton<IDeviceSignIn>(static sp => new GitHubDeviceSignIn(NoRedirectClient(), sp.GetRequiredService<TimeProvider>()))   // first-run decision 13: GitHub's device flow
            .AddSingleton<IMcpConnectionClient>(static _ => new McpConnectionClient(new HttpClient()))
            .AddSingleton<IConnectionToolPort>(static sp => new ConnectionToolAdapter(sp.GetRequiredService<IConnectionStore>(), sp.GetRequiredService<IConnectionSecrets>(), sp.GetRequiredService<IMcpConnectionClient>(), NoRedirectClient(), sp.GetRequiredService<ITextScrubber>()))
            .AddSingleton<IBrowserOpener>(static _ => new BrowserOpener())
            .AddSingleton<ICommandCredentials>(static _ => new CommandCredentials(new ProcessToolRunner())).AddSingleton<IGitHubCliLogin>(static _ => new GhCliLogin(new ProcessToolRunner()))   // first-run decisions 13, 14: the gh login and its command: credential
            .AddSingleton<IConnectionCredentials>(static sp => new ConnectionCredentials(sp.GetRequiredService<IConnectionStore>(), sp.GetRequiredService<IConnectionSecrets>(), sp.GetRequiredService<ISecretPointers>(), sp.GetRequiredService<ICommandCredentials>()))   // #2508: the one token order (connection first, profile pointer second) for the github, slack and linear feeds
            .AddSingleton<IKnownRepos>(static sp => new Connections.GitHub.GitHubKnownRepos(sp.GetRequiredService<IConnectionStore>(), NoRedirectClient(), sp.GetRequiredService<IConnectionCredentials>()))   // first-run gap 7: the scan's 'known'
            .AddSingleton<IGitHubAccount>(static sp => new Connections.GitHub.GitHubConnectionAccount(sp.GetRequiredService<IConnectionStore>(), sp.GetRequiredService<IConnectionPresetCatalog>(), NoRedirectClient(), sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<IConnectionCredentials>())).AddSingleton<Core.Boards.IGitHubIssueStateReader>(static sp => new Connections.GitHub.GitHubClosedIssueReader(sp.GetRequiredService<IConnectionStore>(), NoRedirectClient(), sp.GetRequiredService<IConnectionCredentials>()))   // #2499: GitHub account + board closed-issue lookup
            .AddSingleton<IPollCursors, SqlitePollCursors>()   // PR 11: poll cursors in ledger.db
            .AddSingleton<IEventPoller>(static sp => new GitHubEventPoller(NoRedirectClient(), sp.GetRequiredService<IConnectionSecrets>(), sp.GetRequiredService<TimeProvider>(), approved: sp.GetService<IApprovedProfile>()))
            .AddSingleton<IEventPoller>(static sp => new LinearEventPoller(NoRedirectClient(), sp.GetRequiredService<IConnectionSecrets>(), sp.GetRequiredService<TimeProvider>()))
            .AddSingleton<IEventPoller>(static sp => new SlackEventPoller(NoRedirectClient(), sp.GetRequiredService<IConnectionSecrets>(), sp.GetRequiredService<TimeProvider>()))
            .AddSingleton<IEventPoller>(static sp => new GoogleCalendarPoller(NoRedirectClient(), sp.GetRequiredService<IConnectionSecrets>(), sp.GetRequiredService<TimeProvider>()))
            .AddSingleton<ISignInSession>(static sp => new LoopbackSignIn(sp.GetRequiredService<IOAuthClient>(), sp.GetRequiredService<IBrowserOpener>(), TimeSpan.FromMinutes(5), System.Security.Cryptography.RandomNumberGenerator.GetBytes));

    // A poller sends the connection's token, so its client never follows a redirect on its own: the poller refuses one that leaves the preset's host.
    private static HttpClient NoRedirectClient() => new(_noRedirect, disposeHandler: false);

    private static readonly SocketsHttpHandler _noRedirect = new() { AllowAutoRedirect = false };
}
