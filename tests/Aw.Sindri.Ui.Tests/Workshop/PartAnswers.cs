using System.Text.Json;

namespace Aw.Sindri.Ui.Tests.Workshop;

/// <summary>What a page answers for one part, as page-part.js writes it.</summary>
internal static class PartAnswers
{
    internal const string PayButton = """{"tag":"button","type":"","id":"pay","testId":"pay-now","role":"button","name":"Pay now","within":"checkout","disabled":true,"item":2,"items":5"""
        + ""","path":"/checkout","left":0.25,"top":0.5,"width":0.1,"height":0.05,"windowWidth":1280,"windowHeight":800}""";

    internal static string Named(string name) => $$"""{"tag":"p","name":{{Quoted(name)}},"path":"/","left":0,"top":0,"width":1,"height":1,"windowWidth":10,"windowHeight":10}""";

    /// <summary>A text as a JSON string.</summary>
    internal static string Quoted(string text) => $"\"{JsonEncodedText.Encode(text)}\"";
}
