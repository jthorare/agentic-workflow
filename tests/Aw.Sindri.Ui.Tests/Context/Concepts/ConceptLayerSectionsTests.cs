using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Context;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Context.Concepts;
using Aw.Sindri.Ui.Views.Context.Concepts;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Context.Concepts;

/// <summary>The concept list shows pinned, changed lately and all by size (#2976): headers, tiles, "+N more", Other last, and arrow keys that pass over the headers.</summary>
[Lane(TestLane.Integration)]
public sealed class ConceptLayerSectionsTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly MapRebuildView _idle = new(MapRebuildPhases.Idle, Progress: null, RetryAt: null, Stale: false, Failed: null);

    private static ContextConcept Concept(string key, string name, int files, int? daysAgo = null) =>
        AConcepts.Concept("concept:" + key, name, code: files) with { LastChanged = daysAgo is { } d ? _now.AddDays(-d) : null };

    private static PinView Pin(string key) => new(key, key, "def of " + key, [], [], FolderRules: 0, "profile", "approved", Change: null);

    private static ConceptLayerViewModel Layer(IReadOnlyList<ContextConcept> concepts, ConceptOther? other = null, params PinView[] pins)
    {
        var layer = new ConceptLayerViewModel(_ => { }, new FakeTimeProvider(_now));
        layer.WirePins(_ => { }, () => "api", TimeZoneInfo.Utc);
        layer.Show(AConcepts.Ok(concepts, other));
        layer.ShowPins(new PinsView(1, "api", "file-h", "v1", pins, _idle));
        return layer;
    }

    private static string[] Texts(ConceptLayerViewModel layer) => [.. layer.Rows.Select(r => r switch
    {
        ConceptHeaderRow h => "# " + h.Text,
        ConceptMoreRow m => m.Text,
        ConceptTileViewModel t => t.Name,
        _ => "?",
    })];

    [Fact]
    public void Rows_run_pinned_then_changed_lately_then_all_by_size_with_other_last()
    {
        var layer = Layer(
            [Concept("auth", "Auth", 5), Concept("billing", "Billing", 50), Concept("sync", "Sync", 20, daysAgo: 2), Concept("notify", "Notify", 90)],
            AConcepts.Other(code: 3),
            Pin("auth"));

        Assert.Equal(["# Pinned", "Auth", "# Changed lately", "Sync", "# All concepts, by size", "Notify", "Billing", "Other"], Texts(layer));
    }

    [Fact]
    public void A_section_with_no_concepts_has_no_header()
    {
        var layer = Layer([Concept("billing", "Billing", 50), Concept("notify", "Notify", 90)]);

        Assert.Equal(["# All concepts, by size", "Notify", "Billing"], Texts(layer));
    }

    [Fact]
    public void Ten_pins_show_eight_and_a_plus_two_more_line()
    {
        var keys = Enumerable.Range(1, 10).Select(i => "p" + i).ToList();
        var layer = Layer([.. keys.Select(k => Concept(k, k, 1))], other: null, [.. keys.Select(Pin)]);

        var texts = Texts(layer);

        Assert.Equal("# Pinned", texts[0]);
        Assert.Equal(["p1", "p2", "p3", "p4", "p5", "p6", "p7", "p8", "+2 more"], texts[1..]);
    }

    [Fact]
    public async Task Arrow_keys_pass_over_the_headers()
    {
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ConceptLayerSectionsTests).Assembly).Dispatch(() =>
        {
            var layer = Layer([Concept("auth", "Auth", 5), Concept("sync", "Sync", 20, daysAgo: 2), Concept("notify", "Notify", 90)], other: null, Pin("auth"));
            var view = new ConceptLayerView { DataContext = layer };
            var window = new Window { Content = view, Width = 1280, Height = 700 };
            try
            {
                window.Show();
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var rows = view.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("result-open")).ToList();
                _ = rows[0].Focus(NavigationMethod.Tab);

                window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, keySymbol: null);
                Dispatcher.UIThread.RunJobs();

                Assert.Equal(3, rows.Count);
                Assert.Same(rows[1], window.FocusManager?.GetFocusedElement());   // Auth -> Sync, over the "Changed lately" header
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, TestContext.Current.CancellationToken);
    }
}
