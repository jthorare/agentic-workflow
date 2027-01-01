using System.Globalization;
using System.Text.Json.Nodes;

namespace Aw.Hooks.Features.Protocol.Pipeline;

internal sealed partial class HookCall
{

    private string JudgeDir => State + "/judge/limits";

    private const int SlotCount = 4;

    private string SlotPath(int index) => string.Create(CultureInfo.InvariantCulture, $"{JudgeDir}/slot-{index}");

    private IDisposable? Slot(out string pending)
    {
        for (var i = 0; i < SlotCount; i++)
        {
            var slot = Files.Acquire(SlotPath(i) + ".lock", 0);
            if (slot != null)
            {
                pending = SlotPath(i) + ".pending";
                return slot;
            }
        }
        pending = "";
        return null;
    }

    private bool CircuitOpen(JsonObject? state) => long.TryParse(Field(state, "until"), CultureInfo.InvariantCulture, out var until)
        && Now.ToUnixTimeSeconds() < until;

    private bool DrainResults(string path)
    {
        var pending = Enumerable.Range(0, SlotCount).Select(i => SlotPath(i) + ".pending").ToArray();
        if (!pending.Any(Files.Exists))
        {
            return true;
        }

        using var writer = Files.Acquire(path + ".lock", 100);
        if (writer == null)
        {
            return false;
        }

        var results = pending.Where(Files.Exists).Select(file => (File: file, Result: Files.Read(file)));
        foreach (var row in results.OrderBy(row => row.Result, StringComparer.Ordinal))
        {
            if (row.Result == null || !RecordTimeout(path, row.Result.EndsWith(":True", StringComparison.Ordinal)))
            {
                return false;
            }

            Files.Remove(row.File);
            if (Files.Exists(row.File))
            {
                return false;
            }
        }
        return true;
    }

    private bool RecordTimeout(string path, bool timeout)
    {
        var prior = Parse(Files.Read(path));
        if (CircuitOpen(prior))
        {
            return true;
        }

        if (!timeout)
        {
            if (prior != null)
            {
                Files.Remove(path);
            }

            return !Files.Exists(path);
        }

        var count = Number(prior, "timeouts") + 1;
        var row = new JsonObject { ["timeouts"] = count % 3, ["until"] = count >= 3 ? Now.ToUnixTimeSeconds() + 30 : 0 };
        return Files.Save(path, row.ToJsonString());
    }
}
