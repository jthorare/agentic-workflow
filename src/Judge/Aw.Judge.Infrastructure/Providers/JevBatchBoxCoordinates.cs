namespace Aw.Judge.Infrastructure.Providers;

/// <summary>Bounding-box coordinates returned for a 'box' question.</summary>
/// <param name="Top">The top coordinate.</param>
/// <param name="Left">The left coordinate.</param>
/// <param name="Bottom">The bottom coordinate.</param>
/// <param name="Right">The right coordinate.</param>
internal sealed record JevBatchBoxCoordinates(double Top, double Left, double Bottom, double Right);
