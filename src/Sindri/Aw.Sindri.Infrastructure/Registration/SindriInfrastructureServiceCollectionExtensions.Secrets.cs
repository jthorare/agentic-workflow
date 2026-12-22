using System.Text.Json;
using Aw.Kernel.Ids;
using Aw.Redaction;
using Aw.Sindri.Core.Auth;
using Aw.Sindri.Core.Challenges;
using Aw.Sindri.Core.Checks;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Connections.OAuth;
using Aw.Sindri.Core.Connections.Polling;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.EngineReads;
using Aw.Sindri.Core.Evolve;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Docs;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Graph.Templates;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Judge;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Leftovers;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Core.Locks;
using Aw.Sindri.Core.Mcp;
using Aw.Sindri.Core.Memory;
using Aw.Sindri.Core.Messages;
using Aw.Sindri.Core.ModelHistory;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Resources;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Denials;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Core.Secrets;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Toolkits;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Core.Workflow.Blocks;
using Aw.Sindri.Core.Workflow.Engine.Effects;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Auth;
using Aw.Sindri.Infrastructure.Challenges;
using Aw.Sindri.Infrastructure.Checks;
using Aw.Sindri.Infrastructure.Connections;
using Aw.Sindri.Infrastructure.Connections.Polling;
using Aw.Sindri.Infrastructure.Control;
using Aw.Sindri.Infrastructure.Deploy;
using Aw.Sindri.Infrastructure.Evidence;
using Aw.Sindri.Infrastructure.Evolve;
using Aw.Sindri.Infrastructure.Forge;
using Aw.Sindri.Infrastructure.Judge;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Lease;
using Aw.Sindri.Infrastructure.Ledger;
using Aw.Sindri.Infrastructure.Leftovers;
using Aw.Sindri.Infrastructure.Locks;
using Aw.Sindri.Infrastructure.Mcp;
using Aw.Sindri.Infrastructure.Memory;
using Aw.Sindri.Infrastructure.Messages;
using Aw.Sindri.Infrastructure.Notifications;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Profile;
using Aw.Sindri.Infrastructure.Resources;
using Aw.Sindri.Infrastructure.Sandbox;
using Aw.Sindri.Infrastructure.Sandbox.Launch;
using Aw.Sindri.Infrastructure.Secrets;
using Aw.Sindri.Infrastructure.Sessions;
using Aw.Sindri.Infrastructure.Setup;
using Aw.Sindri.Infrastructure.Skills;
using Aw.Sindri.Infrastructure.Text;
using Aw.Sindri.Infrastructure.Toolkits;
using Aw.Sindri.Infrastructure.Views;
using Aw.Sindri.Infrastructure.Workflow;
using Aw.Sindri.Infrastructure.Workflow.Code;
using Aw.Sindri.Infrastructure.Worktrees;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Infrastructure.Registration;

/// <summary>The secret writers and prompts.</summary>
public static partial class SindriInfrastructureServiceCollectionExtensions
{
    private static IServiceCollection AddSecretInfrastructure(this IServiceCollection services)
        => services
            .AddSingleton<ISindriHome, SettingsSindriHome>()
            .AddSingleton<ISecretWriter>(static sp => new KeychainSecretWriter(new ProcessToolRunner(), sp.GetRequiredService<ISindriHome>()))   // the key into the OS store, else an owner-only file
            .AddSingleton<YamlSourceTokenProfileWriter>()
            .AddSingleton<ISourceTokenProfileWriter>(static sp => sp.GetRequiredService<YamlSourceTokenProfileWriter>())
            .AddSingleton<ILinearWriteTokenWriter>(static sp => sp.GetRequiredService<YamlSourceTokenProfileWriter>())
            .AddSingleton<ILinearProfileEditCheck>(static sp => sp.GetRequiredService<YamlSourceTokenProfileWriter>())
            .AddSingleton<ISecretPrompts, TerminalSecretPrompts>();                                       // the owner at the terminal, no echo for the token                      // the source pointer line in the live profile
}
