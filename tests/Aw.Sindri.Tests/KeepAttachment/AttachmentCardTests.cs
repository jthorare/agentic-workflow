using Aw.Kernel.Testing;
using Aw.Sindri.Core.Attachments;

namespace Aw.Sindri.Tests.KeepAttachment;

/// <summary>Issue 6083: a step sees the files of its own card, and only Sindri says which card that is.</summary>
[Lane(TestLane.Unit)]
public sealed class AttachmentCardTests
{
    [Theory]
    [InlineData("""{"kind":"board_binding","boardCard":"crd-1"}""", null, "crd-1")]
    [InlineData("""{"kind":"manual"}""", """{"boardCard":"crd-2"}""", "crd-2")]
    [InlineData("""{"kind":"manual","cardId":"crd-1","launchCard":"crd-1","payload":{"cardId":"crd-1","boardCard":"crd-1"}}""", null, null)]
    [InlineData("""{"boardCard":"mate"}""", null, null)]
    [InlineData("""{"boardCard":"LCH-1"}""", null, null)]
    [InlineData("not json", null, null)]
    [InlineData(null, null, null)]
    public void Only_a_card_Sindri_wrote_counts(string? trigger, string? began, string? card) => Assert.Equal(card, AttachmentCard.Of(trigger, began)?.Value);
}
