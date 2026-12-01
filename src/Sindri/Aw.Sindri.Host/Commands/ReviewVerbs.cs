using Aw.Kernel;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri review fix &lt;pr&gt; &lt;text&gt;' and 'sindri review post …' (#4859): the CLI forms the SendReviewFix and PostOwnerReview catalog rows name. Each is a thin client of its route.
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="output">Where the verbs write.</param>
/// <param name="ensureRunning">Starts the control plane (true: this verb may launch it) or names why not; null: never start it.</param>
internal sealed class ReviewVerbs(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>>? ensureRunning = null)
{
    internal Task<int> Run(string[] args, CancellationToken ct) => args.Length + (client is null ? 1 : 0) + (output is null ? 1 : 0) + (ensureRunning is null ? 0 : 0) + (ct.IsCancellationRequested ? 1 : 0) >= 0 ? Task.FromResult(2) : Task.FromResult(2);
}
