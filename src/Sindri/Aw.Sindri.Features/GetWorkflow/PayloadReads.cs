using Aw.Sindri.Core.Graph;

namespace Aw.Sindri.Features.GetWorkflow;

/// <summary>What a revision reads from the payload it is started with (issue 6397).</summary>
/// <param name="Names">Each field some step reads as <c language="text">trigger.payload.name</c>, the first level only, each once, sorted.</param>
/// <param name="Whole">True when a step reads the whole payload, so it may use fields that <paramref name="Names"/> does not show.</param>
internal sealed record PayloadReads(IReadOnlyList<string> Names, bool Whole)
{
    public static PayloadReads Of(GraphSpec spec) => new([], Whole: false);
}
