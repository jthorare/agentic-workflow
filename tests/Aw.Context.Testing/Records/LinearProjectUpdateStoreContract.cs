using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Xunit;

namespace Aw.Context.Testing.Records;

/// <summary>
/// The contract every <see cref="ILinearProjectUpdateStore"/> honours (migration 0038, boards spec D5): a project's updates read back newest first without another project's,
/// the same id twice keeps the later write, and the limit caps the list.
/// </summary>
/// <typeparam name="TStore">The implementation.</typeparam>
public abstract class LinearProjectUpdateStoreContract<TStore>
    where TStore : ILinearProjectUpdateStore
{
    private static readonly string _owner = typeof(TStore).Name;
    private static readonly DateTimeOffset _at = new(2026, 12, 15, 9, 0, 0, TimeSpan.Zero);
    private static readonly ExternalId _p1 = ExternalId.From("p1");

    /// <summary>A fresh, empty store.</summary>
    /// <returns>The store.</returns>
    protected abstract TStore Create();

    private static LinearProjectUpdateRow Update(string id, string project, int minute, string health = "onTrack") =>
        new(ExternalId.From(id), ExternalId.From(project), health, "body " + id, ExternalId.From("user-ada"), _at.AddMinutes(minute));

    /// <summary>A project's updates come back newest first, and another project's stay out.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_projects_updates_come_back_newest_first_and_other_projects_stay_out()
    {
        var store = Create();
        foreach (var update in new[] { Update("u1", "p1", 1), Update("u2", "p1", 3, "atRisk"), Update("u3", "p2", 2) })
        {
            _ = ContractCheck.Ok(_owner, await store.Put(update, CancellationToken.None));
        }

        var read = ContractCheck.Ok(_owner, await store.ForProject(_p1, 10, CancellationToken.None));

        ContractCheck.That(_owner, string.Equals(string.Join(',', read.Select(static u => u.Id.Value)), "u2,u1", StringComparison.Ordinal), "newest first, only the project's own");
        ContractCheck.That(_owner, read[0] == Update("u2", "p1", 3, "atRisk"), "a row reads back whole");
    }

    /// <summary>Putting the same update twice keeps one row with the later text.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Putting_the_same_update_twice_keeps_one_row_with_the_later_text()
    {
        var store = Create();
        _ = ContractCheck.Ok(_owner, await store.Put(Update("u1", "p1", 1), CancellationToken.None));
        _ = ContractCheck.Ok(_owner, await store.Put(Update("u1", "p1", 1, "offTrack") with { Body = "edited" }, CancellationToken.None));

        var read = ContractCheck.Ok(_owner, await store.ForProject(_p1, 10, CancellationToken.None));

        ContractCheck.That(_owner, read.Count == 1 && read[0].Health == "offTrack" && read[0].Body == "edited", "one row, the later write");
    }

    /// <summary>The limit caps the list, and an empty store answers an empty list.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task The_limit_caps_the_list_and_an_empty_store_answers_an_empty_list()
    {
        var store = Create();
        ContractCheck.That(_owner, ContractCheck.Ok(_owner, await store.ForProject(_p1, 5, CancellationToken.None)).Count == 0, "an empty store answers an empty list");
        foreach (var n in Enumerable.Range(1, 4))
        {
            _ = ContractCheck.Ok(_owner, await store.Put(Update("u" + n.ToString(System.Globalization.CultureInfo.InvariantCulture), "p1", n), CancellationToken.None));
        }

        ContractCheck.That(_owner, ContractCheck.Ok(_owner, await store.ForProject(_p1, 2, CancellationToken.None)).Count == 2, "the limit caps the list");
    }
}
