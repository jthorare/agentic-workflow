using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One picture of a proof. It comes over the ssh link by itself, and can be asked for again by itself.</summary>
internal sealed class ProofPicture : ObservableObject
{
    private readonly Func<Task<(ReadOnlyMemory<byte>? Png, string? Problem)>> _read;

    internal ProofPicture(string label, Func<Task<(ReadOnlyMemory<byte>? Png, string? Problem)>> read)
    {
        (Label, _read) = (label, read);
        Load = new PhoneCommand(Read);
    }

    public string Label { get; }

    /// <summary>Gets a value indicating whether the proof has it.</summary>
    public bool IsThere { get; internal set => Set(ref field, value); }

    public bool IsLoading { get; private set => Set(ref field, value); }

    public ReadOnlyMemory<byte>? Png { get; private set => Set(ref field, value); }

    /// <summary>Gets why it isn't there, or null.</summary>
    public string? Problem { get; private set => Set(ref field, value); }

    public string AgainSpoken => $"Try again, {Label}";

    /// <summary>Gets what reads it, and reads it again.</summary>
    public PhoneCommand Load { get; }

    private async Task Read()
    {
        (IsLoading, Problem) = (true, null);
        var (png, problem) = await _read().ConfigureAwait(true);
        (Png, Problem, IsLoading) = (png, problem, false);
    }
}
