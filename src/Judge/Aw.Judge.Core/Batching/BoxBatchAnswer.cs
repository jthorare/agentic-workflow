namespace Aw.Judge.Core.Batching;

/// <summary>A bounding-box question's located region (normalized coordinates) and confidence.</summary>
/// <param name="Top">The top coordinate.</param>
/// <param name="Left">The left coordinate.</param>
/// <param name="Bottom">The bottom coordinate.</param>
/// <param name="Right">The right coordinate.</param>
/// <param name="Confidence">How sure, 0 to 1.</param>
public sealed record BoxBatchAnswer(double Top, double Left, double Bottom, double Right, double Confidence) : BatchAnswer;
