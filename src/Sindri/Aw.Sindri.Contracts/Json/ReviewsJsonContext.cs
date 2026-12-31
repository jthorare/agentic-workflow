using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Json;

/// <summary>Wire types for Reviews.</summary>
[JsonSerializable(typeof(Reviews.LibraryAwSwitch))]
[JsonSerializable(typeof(Reviews.LibraryRootAdd))]
[JsonSerializable(typeof(Reviews.LibraryRootChanged))]
[JsonSerializable(typeof(Reviews.LibraryView))]
[JsonSerializable(typeof(Reviews.ReadPullsSaved))]
[JsonSerializable(typeof(Reviews.ReadPullsSend))]
[JsonSerializable(typeof(Reviews.ReviewActionRan))]
[JsonSerializable(typeof(Reviews.ReviewActionSend))]
[JsonSerializable(typeof(Reviews.ReviewActionWorkflowPayload))]
[JsonSerializable(typeof(Reviews.ReviewFindingPosted))]
[JsonSerializable(typeof(Reviews.ReviewFindingSend))]
[JsonSerializable(typeof(Reviews.ReviewFixSend))]
[JsonSerializable(typeof(Reviews.ReviewFixSent))]
[JsonSerializable(typeof(Reviews.ReviewList))]
[JsonSerializable(typeof(Reviews.ReviewLoginSave))]
[JsonSerializable(typeof(Reviews.ReviewLoginSaved))]
[JsonSerializable(typeof(Reviews.ReviewPage))]
[JsonSerializable(typeof(Reviews.ReviewSettingsRead))]
[JsonSerializable(typeof(Reviews.ReviewSettingsSave))]
[JsonSerializable(typeof(Reviews.ReviewSettingsSaved))]
[JsonSerializable(typeof(Reviews.SubmitPullReviewResult))]
[JsonSerializable(typeof(Reviews.SubmitPullReviewSend))]
public sealed partial class ReviewsJsonContext : JsonSerializerContext;
