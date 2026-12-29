using Aw.Kernel;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.Http;

namespace Aw.Sindri.Ui.Phone.Start;

/// <summary>What the start form says.</summary>
internal static class StartWords
{
    internal const string Title = "New agent";
    internal const string Repo = "Repo";
    internal const string Agent = "Agent";
    internal const string Start = "Start";
    internal const string CheckAgain = "Check again";
    internal const string Reading = "Reading what the computer can start...";
    internal const string Older = "Update Sindri on the computer to start agents from here.";
    internal const string NoRepo = "The computer named no repo. Either none is added there yet, or Sindri couldn't read them.";   // why: the computer answers an empty list for both
    internal const string NotOnboarded = "Sindri hasn't finished setting up this repo. You can still start.";
    internal const string Starting = "Starting...";
    internal const string MakingWorktree = "Making the worktree...";
    internal const string Unsure = "Not sure it started.";
    internal const string Checking = "Checking...";
    internal const string NotKept = "Nothing was sent: this phone couldn't save the start. Free some space and try again.";
    private const string LookFirst = "Look on the computer before you forget this start.";   // why: the form is locked, so no other advice can be followed
    internal const string MayBeStarting = "It may still be starting.";
    internal const string Ended = "The agent this start made has ended, so nothing new was started. Forget this start to start a new agent.";

    internal static string Sent(string when) => $"Sent {when}. The agent may be running already.";

    internal static string RepoGone(string repo) => "The repo " + repo + " is gone from the computer. Pick another one.";

    /// <summary>Says what a refused "Check again" leaves open.</summary>
    /// <param name="error">The refusal.</param>
    /// <param name="agent">The agent's name.</param>
    /// <returns>The words.</returns>
    internal static string StillUnsure(Error error, string agent) => Unsure + " " + error.Code switch
    {
        "SND-AGENT-012" => "The computer no longer has that repo. " + LookFirst,
        "SND-AGENT-013" => agent + " isn't ready. " + LookFirst,
        "SND-AGENT-014" => "It may be running already: look on the computer before you forget this start.",   // why: also the answer when the first try's session is there
        _ => Refused(error, agent),
    };

    // why: a start from the phone runs the agent without asking before it acts; the person must know that before the tap
    internal static string On(string computer) => "Starts on " + computer + ", without permission prompts";

    internal static string Unread(Error error) => error.LacksRoute() ? Older : "Couldn't read what the computer can start: " + error.Message;

    internal static string NotInstalled(string agent) => agent + " isn't installed on the computer.";

    internal static string NotSignedIn(string agent) => agent + " isn't signed in on the computer.";

    /// <summary>Says under an agent's name why it can't be started.</summary>
    /// <param name="agent">The agent.</param>
    /// <returns>The words, or null when it is ready.</returns>
    internal static string? NotReady(StartAgentView agent) => agent switch
    {
        { Installed: false } => "Not installed on the computer",
        { SignedIn: false } => "Not signed in on the computer",
        _ => null,
    };

    /// <summary>Says in plain words why the computer didn't start the agent.</summary>
    /// <param name="error">The refusal.</param>
    /// <param name="agent">The agent's name.</param>
    /// <returns>The words.</returns>
    internal static string Refused(Error error, string agent) => error.Code switch
    {
        "SND-AGENT-012" => "The computer no longer has that repo. Pick another one.",
        "SND-AGENT-013" => agent + " isn't ready on the computer. Sign in there, then start again.",
        "SND-AGENT-014" => NotStarted(error.Message),
        "SND-AGENT-017" => "The prompt is longer than 8,000 characters. Shorten it.",
        _ when error.LacksRoute() => Older,
        _ => "The computer didn't start it: " + error.Message,
    };

    // why: the reason is Sindri's own sentence. A phone often gets one without the cause, because it can't be told folders of the computer
    private static string NotStarted(string reason) => reason switch
    {
        _ when reason.StartsWith("the worktree was not made within", StringComparison.Ordinal) =>
            "The computer couldn't make the worktree in 60 seconds. Try again, or turn Worktree off.",
        _ when reason.StartsWith("the worktree could not be made", StringComparison.Ordinal) =>
            "The computer couldn't make the worktree. Check the repo there, or turn Worktree off.",
        _ when reason.Contains("tmux", StringComparison.Ordinal) => "The computer couldn't start it. Check tmux there, then try again.",
        _ => "The computer couldn't start it. Look at Sindri on the computer, then try again.",
    };
}
