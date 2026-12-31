using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Json;

/// <summary>HTTP request and response bodies for Reviews.</summary>
[JsonSerializable(typeof(Reviews.Http.GetReviewReadinessRequest))]
[JsonSerializable(typeof(Reviews.Http.GetReviewReadinessResponse))]
[JsonSerializable(typeof(Reviews.Http.RecordReviewReceiptRequest))]
[JsonSerializable(typeof(Reviews.Http.RecordReviewReceiptResponse))]
[JsonSerializable(typeof(Reviews.Http.ReviewContextMapRequest))]
[JsonSerializable(typeof(Reviews.Http.ReviewContextMapResponse))]
public sealed partial class ReviewsHttpJsonContext : JsonSerializerContext;
