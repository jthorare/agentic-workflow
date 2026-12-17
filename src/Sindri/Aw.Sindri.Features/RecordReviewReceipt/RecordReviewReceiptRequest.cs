using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.RecordReviewReceipt;

/// <summary>
/// Record that the calling reviewer session reviewed a pull request's current diff (POST /sindri/reviews/receipts; issue 5222, position 03).
/// Only a session Sindri launched may call it; Sindri reads every key (head, base, merge base, diff) from the forge itself.
/// </summary>
/// <param name="Link">The pull request's link.</param>
/// <param name="Secret">The launch secret the reviewer proves its launch with (header X-Sindri-Launch-Secret, never in the body or a log).</param>
/// <param name="Findings">The findings the reviewer raised (position 03b): stored on the receipt as the reviewer stated them; null for none.</param>
public sealed record RecordReviewReceiptRequest(string Link, [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<Core.Reviews.Readiness.ReceiptFinding>? Findings = null, [property: System.Text.Json.Serialization.JsonIgnore] Core.Launches.LaunchSecret? Secret = null) : ICommand<RecordReviewReceiptResponse>;
