using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Tests.Launching;

internal sealed class FakeStepResumes : IStepResumes
{
    public const string Worktree = "/work/demo/.claude/worktrees/wf-dev-1";

    public List<LaunchId> Asked { get; } = [];

    /// <summary>Set to make every rebuild fail.</summary>
    public string? Refusal { get; set; }

    public ValueTask<Result<LaunchRequest>> Rebuild(LaunchRow step, LaunchId launch, SessionId session, CancellationToken cancellationToken)
    {
        Asked.Add(step.Id);
        if (Refusal is { } why)
        {
            return ValueTask.FromResult<Result<LaunchRequest>>(SindriErrors.LaunchNoSession.With(why));
        }

        var policy = new StepPolicy(["Bash(git status:*)"], StepPermissionMode.Default, Worktree);
        var args = new StepArgs(Model: "opus", policy, new StepRef("build", "run_agent"), "brief");
        return ValueTask.FromResult<Result<LaunchRequest>>(new LaunchRequest(
            launch, step.Item, step.Target, LaunchMode.Resume, Attended: false, "/work/demo", Instance: null, Worktree, args, Run: null, session)
        {
            ByPerson = true,
        });
    }
}
