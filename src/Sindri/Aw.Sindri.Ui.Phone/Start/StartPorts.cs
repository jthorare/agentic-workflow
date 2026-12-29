using Aw.Kernel;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Start;

/// <summary>What the start form needs of its computer and its phone.</summary>
/// <param name="Computer">Reads the computer's name.</param>
/// <param name="Read">Reads what can be started and the last choices.</param>
/// <param name="Send">Starts an agent.</param>
/// <param name="NewActId">Makes the key of one start.</param>
/// <param name="Prompt">Where the typed prompt and a start under way are kept.</param>
/// <param name="Slow">Ends when a start has taken so long that the form says so.</param>
/// <param name="Clock">Says when a start was sent, in the phone's time.</param>
/// <param name="Started">A start was answered: the session's name, and whether the form is still on the screen.</param>
internal sealed record StartPorts(
    Func<string> Computer,
    Func<CancellationToken, Task<Result<AgentLastStartView>>> Read,
    Func<StartAgentRequest, Task<Result<AgentStartedView>>> Send,
    Func<string> NewActId,
    KeptPrompt Prompt,
    Func<Task> Slow,
    TimeProvider Clock,
    Action<string, bool> Started);
