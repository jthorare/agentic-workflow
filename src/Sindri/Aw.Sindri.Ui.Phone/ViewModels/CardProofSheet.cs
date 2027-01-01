using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The newest proof of a card's repair: its verdict, what was checked and its two pictures.</summary>
internal sealed class CardProofSheet : BoardSheet
{
    private readonly string _card;

    internal CardProofSheet(PhoneBoardCard card, BoardSheetPorts ports)
        : base("Proof", ports)
    {
        (_card, Heading) = (card.Id, card.Title);
        Again = new PhoneCommand(Load);
        Pictures =
        [
            new ProofPicture(Labels.ProofBefore, () => Picture("old")),
            new ProofPicture(Labels.ProofAfter, () => Picture("new")),
        ];
    }

    public string Heading { get; }

    /// <summary>Gets the proof, or null before it was read.</summary>
    public BoardCardProof? Proof
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(IsShown));
            OnChanged(nameof(IsMissing));
        }
    }

    /// <summary>Gets a value indicating whether there is a check or a proof.</summary>
    public bool IsShown => Proof is { IsShown: true };

    /// <summary>Gets a value indicating whether nobody handed in a check.</summary>
    public bool IsMissing => Proof is { IsShown: false };

    public IReadOnlyList<ProofPicture> Pictures { get; }

    public PhoneCommand Again { get; }

    internal override Task Load() => Busy(Read);

    private async Task Read()
    {
        var read = await Api.GetCardProof(Address, _card, CancellationToken.None).ConfigureAwait(true);
        if (read.IsError)
        {
            Problem = Explain(read.Error);
            return;
        }

        Proof = BoardCardProof.Of(read.Value);
        var there = read.Value.Proof?.Pictures ?? [];
        (Pictures[0].IsThere, Pictures[1].IsThere) = (there.Contains("old", StringComparer.Ordinal), there.Contains("new", StringComparer.Ordinal));
        // why: side by side, as each picture crosses the ssh link; one that fails has its own "Try again"
        await Task.WhenAll(Pictures.Where(static p => p.IsThere).Select(static p => p.Load.Run())).ConfigureAwait(true);
    }

    private async Task<(ReadOnlyMemory<byte>? Png, string? Problem)> Picture(string side)
    {
        var read = await Api.GetProofPicture(Address, _card, side, CancellationToken.None).ConfigureAwait(true);
        if (read.IsError)
        {
            return (null, Explain(read.Error));
        }

        var bytes = new byte[read.Value.Png.Length];
        return Convert.TryFromBase64String(read.Value.Png, bytes, out var written) && IsPng(bytes.AsSpan(0, written))
            ? (bytes.AsMemory(0, written), null)
            : (null, "The computer sent no readable picture.");
    }

    private static bool IsPng(ReadOnlySpan<byte> bytes) => bytes.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47]);
}
