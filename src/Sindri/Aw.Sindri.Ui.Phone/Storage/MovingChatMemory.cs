using Aw.Sindri.Ui.Phone.Chat;

namespace Aw.Sindri.Ui.Phone.Storage;

/// <summary>The memory of a chat whose session changes its id: what was kept goes with it.</summary>
/// <param name="first">Where it is kept at first.</param>
internal sealed class MovingChatMemory(IChatMemory first) : IChatMemory
{
    private IChatMemory _place = first;
    private KeptChat? _kept;

    /// <inheritdoc />
    public KeptChat? Load() => _kept = _place.Load();

    /// <inheritdoc />
    public void Save(KeptChat chat) => _place.Save(_kept = chat);

    /// <inheritdoc />
    public void SaveSoon(KeptChat chat) => _place.SaveSoon(_kept = chat);

    /// <inheritdoc />
    public void Flush() => _place.Flush();

    /// <summary>Keeps the chat at its new place from here on, with what is kept now.</summary>
    /// <param name="next">The new place.</param>
    internal void Move(IChatMemory next)
    {
        _place.Flush();
        _place = next;
        // why: an empty one would take away what a person typed there before
        if (_kept is { } kept && (kept.Draft.Length > 0 || kept.Messages.Count > 0))
        {
            next.Save(kept);
        }
    }
}
