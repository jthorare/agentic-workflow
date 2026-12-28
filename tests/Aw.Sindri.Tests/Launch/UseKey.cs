using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Tests.Launch;

/// <summary>A profile that says which agents the computer may use ('workflow.agent.use').</summary>
internal static class UseKey
{
    public static LoadedProfile Profile(string use) => On(new SindriProfile(1, "thor"), use);

    public static LoadedProfile On(SindriProfile profile, string use) =>
        new(profile with { Workflow = new WorkflowSettings(Agent: new WorkflowAgentSettings { Use = use }) }, ProfileHash.From(new string('a', 64)), "/home/profile.yaml");
}
