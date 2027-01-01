using System.Globalization;
using Aw.Context.Core.ConceptSynthesis;
using Aw.Context.Testing.Vectors;

namespace Aw.Context.Tests.ConceptSynthesis;

/// <summary>The lists found with the last grouping's lists are the ones found without them.</summary>
[Trait("Lane", "unit")]
public sealed class NeighbourSearchTests
{
    private static readonly FakeVectorScan _scan = new();
    private static readonly float[] _east = [1f, 0f];
    private static readonly float[] _north = [0f, 1f];

    // Few distinct directions, so many scores tie and many records have the same vector.
    private static float[] Direction(int number)
    {
        float[] vector = [(number % 5) - 2, (number / 5 % 5) - 2, (number / 25 % 5) - 2, 1f];
        var norm = MathF.Sqrt(vector.Sum(v => v * v));
        return Array.ConvertAll(vector, v => v / norm);
    }

    private static List<RecordVector> Rows(SortedDictionary<int, int> store) =>
        [.. store.Select(s => new RecordVector(string.Create(CultureInfo.InvariantCulture, $"r:{s.Key:D4}"), "v1", "x", Direction(s.Value)))];

    private static void Same(NeighbourLists expected, NeighbourLists actual)
    {
        Assert.Equal(expected.Records, actual.Records, StringComparer.Ordinal);
        Assert.Equal(expected.Prints, actual.Prints);
        for (var row = 0; row < expected.Lists.Count; row++)
        {
            Assert.Equal(expected.Lists[row], actual.Lists[row]);
        }
    }

    [Theory]
    [InlineData(1, 60, 8)]
    [InlineData(2, 60, 3)]
    [InlineData(3, 6, 8)]
    [InlineData(4, 12, 8)]
    [InlineData(5, 200, 8)]
    public void After_any_mix_of_new_changed_and_removed_records_the_lists_are_those_of_a_search_from_nothing(int seed, int size, int neighbours)
    {
        // A fixed made-up sequence; it only has to be the same in each run.
        var state = (uint)seed;
        int Next(int below)
        {
            state = (state * 1_664_525u) + 1_013_904_223u;
            return (int)((state >> 8) % (uint)below);
        }

        var settings = new GroupingSettings(Neighbours: neighbours);
        var store = new SortedDictionary<int, int>(Enumerable.Range(0, size).ToDictionary(i => i * 10, _ => Next(125)));
        NeighbourLists? last = null;
        for (var round = 0; round < 30; round++)
        {
            for (var change = Next(4); change > 0 && store.Count > 2; change--)
            {
                var key = Next(size * 10);
                var at = store.Keys.ElementAt(Next(store.Count));
                _ = Next(3) switch
                {
                    0 => store.Remove(at),
                    1 => store.TryAdd(key, Next(125)),
                    _ => (store[at] = Next(125)) >= 0,
                };
            }

            var rows = Rows(store);
            var found = NeighbourSearch.Find(rows, settings, _scan, last).Value;
            Same(NeighbourSearch.Find(rows, settings, _scan, last: null).Value, found);
            last = found;
        }
    }

    [Fact]
    public void Lists_made_with_another_neighbour_count_are_not_used()
    {
        var rows = Rows(new SortedDictionary<int, int>(Enumerable.Range(0, 40).ToDictionary(i => i, i => i * 3)));
        var last = NeighbourSearch.Find(rows, new GroupingSettings(Neighbours: 3), _scan, last: null).Value;

        var found = NeighbourSearch.Find(rows, new GroupingSettings(Neighbours: 8), _scan, last).Value;

        Same(NeighbourSearch.Find(rows, new GroupingSettings(Neighbours: 8), _scan, last: null).Value, found);
    }

    [Fact]
    public void Vectors_of_another_dimension_than_the_last_ones_are_all_searched_again()
    {
        var last = NeighbourSearch.Find([new RecordVector("r:0001", "v1", "x", _east), new RecordVector("r:0002", "v1", "x", _north)], new GroupingSettings(), _scan, last: null).Value;
        var rows = Rows(new SortedDictionary<int, int> { [1] = 4, [2] = 9 });

        Same(NeighbourSearch.Find(rows, new GroupingSettings(), _scan, last: null).Value, NeighbourSearch.Find(rows, new GroupingSettings(), _scan, last).Value);
    }
}
