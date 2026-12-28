using Aw.Kernel;

namespace Aw.Sindri.Core.Graph.Blocks;

// The model port of a test run: no model is asked.
public static partial class GraphFence
{
    private sealed class FencedModel(IGraphModelPort live) : IGraphModelPort
    {
        public ValueTask<Result<string>> Ask(string prompt, CancellationToken cancellationToken)
        {
            if (!GraphTestRecorder.Active)
            {
                return live.Ask(prompt, cancellationToken);
            }

            GraphTestRecorder.Record("model not run");
            return Done("{}");
        }

        // why: the live port's answer carries its exit code and its tokens (#3805); the default Answer would call Ask and drop both
        public ValueTask<Result<ModelAnswer>> Answer(string prompt, CancellationToken cancellationToken)
        {
            if (!GraphTestRecorder.Active)
            {
                return live.Answer(prompt, cancellationToken);
            }

            GraphTestRecorder.Record("model not run");
            return Done(new ModelAnswer("{}"));
        }

        public ValueTask<Result<ModelAnswer>> AnswerWithoutTools(string prompt, CancellationToken cancellationToken)
        {
            if (!GraphTestRecorder.Active)
            {
                return live.AnswerWithoutTools(prompt, cancellationToken);
            }

            GraphTestRecorder.Record("model not run");
            return Done(new ModelAnswer("{}"));
        }

        public string Untrusted(string source, string text) => live.Untrusted(source, text);
    }
}
