using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Infrastructure.Launch.Usage;

/// <summary>What was read of one transcript: the byte just past its last complete line, and each message by id with its timestamp.</summary>
internal sealed class FileState
{
    /// <summary>The model of a turn counted before any line named one.</summary>
    public const string UnknownModel = "unknown";

    public long Offset { get; set; }

    /// <summary>True when this state changed since it was last saved to the read cache.</summary>
    public bool Dirty { get; set; }

    /// <summary>True when the saved rows of this transcript can't be added to and must be written again whole (the file was read again from byte 0).</summary>
    public bool Rewrite { get; set; }

    /// <summary>The ids of the messages added or changed since this state was last saved; the next save writes only these.</summary>
    public HashSet<string> ChangedIds { get; } = new(StringComparer.Ordinal);

    /// <summary>Marks everything as saved.</summary>
    public void MarkSaved()
    {
        Dirty = false;
        Rewrite = false;
        ChangedIds.Clear();
    }

    /// <summary>Marks everything as unsaved, so the next save writes this transcript whole.</summary>
    public void MarkUnsaved()
    {
        Dirty = true;
        Rewrite = true;
    }

    /// <summary>The model the lines so far named, for a transcript that names it apart from the counts (Codex).</summary>
    public string Model { get; set; } = UnknownModel;

    /// <summary>The running token total of the last counted turn, for a transcript that reports the same turn again (Codex); -1 before the first.</summary>
    public long Previous { get; set; } = -1;

    /// <summary>Forgets everything read, for a transcript that got smaller and is read again from byte 0.</summary>
    public void Restart()
    {
        Messages.Clear();
        ChangedIds.Clear();
        Model = UnknownModel;
        Previous = -1;
        Dirty = true;
        Rewrite = true;
    }

    /// <summary>Takes one message or turn in, under its id.</summary>
    public void Add(string id, DateTimeOffset? at, ModelTokens tokens)
    {
        Messages[id] = (at, tokens);
        _ = ChangedIds.Add(id);
    }

    /// <summary>Moves to the byte just past the last complete line read; the state is dirty when that moved.</summary>
    public void Advance(long offset)
    {
        Dirty |= offset != Offset;
        Offset = offset;
    }

    public Dictionary<string, (DateTimeOffset? At, ModelTokens Tokens)> Messages { get; } = new(StringComparer.Ordinal);
}
