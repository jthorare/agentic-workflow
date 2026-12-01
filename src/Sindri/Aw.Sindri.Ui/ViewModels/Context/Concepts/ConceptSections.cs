namespace Aw.Sindri.Ui.ViewModels.Context.Concepts;

/// <summary>One concept as the sections read it: what it is called, how big it is, when it last changed and whether it is pinned or the "Other" bucket.</summary>
internal sealed record ConceptSectionInput(string Id, string Name, int Files, DateTimeOffset? LastChanged, bool Pinned, bool IsOther);

/// <summary>The concept list split into sections (#2976): pinned, active, all by size, other.</summary>
internal sealed class ConceptSections
{
    internal const int PinnedShown = 8;
    internal const int ActiveShown = 6;
    internal static readonly TimeSpan ActiveWindow = TimeSpan.FromDays(14);

    private ConceptSections(IReadOnlyList<ConceptSectionInput> pinned, int morePinned, IReadOnlyList<ConceptSectionInput> active, IReadOnlyList<ConceptSectionInput> all, ConceptSectionInput? other)
    {
        (Pinned, MorePinned, Active, All, Other) = (pinned, morePinned, active, all, other);
    }

    /// <summary>The pins shown, in the order given, at most <see cref="PinnedShown"/>.</summary>
    internal IReadOnlyList<ConceptSectionInput> Pinned { get; }

    /// <summary>How many pins the cap left out: the "+N more" count.</summary>
    internal int MorePinned { get; }

    /// <summary>The newest changed concepts inside the window, newest first, at most <see cref="ActiveShown"/>.</summary>
    internal IReadOnlyList<ConceptSectionInput> Active { get; }

    /// <summary>Everything else by file count, biggest first, name as the tie-break.</summary>
    internal IReadOnlyList<ConceptSectionInput> All { get; }

    /// <summary>The "Other" bucket; null when there is none. It always draws last.</summary>
    internal ConceptSectionInput? Other { get; }

    /// <summary>Splits the concepts. A concept lands in one section: pinned beats active beats all. <paramref name="now"/> is the clock; this type never reads it.</summary>
    internal static ConceptSections Split(IReadOnlyList<ConceptSectionInput> concepts, DateTimeOffset now)
    {
        _ = (concepts, now, new ConceptSections([], morePinned: 0, [], [], other: null));
        throw new NotSupportedException();
    }
}
