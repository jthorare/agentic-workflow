using Aw.Context.Core.Models;
using Aw.Context.Core.Trust;
using Aw.Kernel;
using Aw.Sindri.Core.Graph.Blocks;
using BlockAnswer = Aw.Sindri.Core.Graph.Blocks.ModelAnswer;

namespace Aw.Sindri.Host.Models;

/// <summary>Answers a prompt block's question through the routed model port under the 'workflowPrompt' route.</summary>
/// <param name="models">The routed model port.</param>
internal sealed class GraphModelPortAdapter(IModelPort models) : IGraphModelPort
{
    private const int MaxTokens = 4096;

    private static readonly TimeSpan _budget = TimeSpan.FromMinutes(5);

    public string Untrusted(string source, string text)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(text);
        return UntrustedFence.Wrap(source, author: null, text);
    }

    public async ValueTask<Result<string>> Ask(string prompt, CancellationToken cancellationToken)
    {
        var answer = await Answer(prompt, cancellationToken).ConfigureAwait(false);
        return answer.IsError ? answer.Error : answer.Value.Text;
    }

    // why: the run's token budget (#3805) counts what the call used, so the answer keeps the port's input and output tokens together
    public ValueTask<Result<BlockAnswer>> Answer(string prompt, CancellationToken cancellationToken) => Call(prompt, noTools: false, cancellationToken);

    public ValueTask<Result<BlockAnswer>> AnswerWithoutTools(string prompt, CancellationToken cancellationToken) => Call(prompt, noTools: true, cancellationToken);

    private async ValueTask<Result<BlockAnswer>> Call(string prompt, bool noTools, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        var answer = await models.Ask(new ModelRequest(ModelPurpose.WorkflowPrompt, prompt, MaxTokens, _budget) { NoTools = noTools }, cancellationToken).ConfigureAwait(false);
        return answer.IsError ? answer.Error : new BlockAnswer(answer.Value.Text) { Tokens = (long)answer.Value.InputTokens + answer.Value.OutputTokens };
    }
}
