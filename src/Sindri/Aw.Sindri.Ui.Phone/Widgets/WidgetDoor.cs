using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.Widgets;

/// <summary>
/// What a widget's button leaves for the app in the shared App Group: a computer's id, one door of a fixed list, a deadline and a nonce. It carries no text,
/// and nobody may trust it before <see cref="IsOpen"/>.
/// </summary>
/// <param name="ComputerId">A saved computer's id, or <see cref="WidgetSnapshot.AllComputersId"/>.</param>
/// <param name="Door">One of the constants here.</param>
/// <param name="ExpiresAt">When it stops to count.</param>
/// <param name="Nonce">Makes it count once.</param>
internal sealed record WidgetDoor(string ComputerId, string Door, DateTimeOffset ExpiresAt, Guid Nonce)
{
    internal const string NeedsYou = "needs-you";
    internal const string Mate = "mate";
    internal const string Reviews = "reviews";
    internal const string Boards = "boards";

    /// <summary>Opens no page: the app reads every computer again.</summary>
    internal const string Refresh = "refresh";

    private const int MaxBytes = 1024;

    private static readonly string[] _doors = [NeedsYou, Mate, Reviews, Boards, Refresh];

    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(WidgetSnapshotJsonContext.Default);

    internal static Result<WidgetDoor> Decode(ReadOnlySpan<byte> utf8Json) =>
        BoundedJsonCodec.Deserialize<WidgetDoor>(utf8Json, MaxBytes, _json, WidgetSnapshotErrors.Bounded);

    internal bool IsOpen(DateTimeOffset now) =>
        _doors.Contains(Door, StringComparer.Ordinal) && Nonce != Guid.Empty && ExpiresAt > now && ExpiresAt <= now + TimeSpan.FromMinutes(5);
}
